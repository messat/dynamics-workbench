using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.SolutionExplorer;

public sealed class SolutionExplorerService(
    IOptions<AlmAutomationOptions> options,
    IWebHostEnvironment environment) : ISolutionExplorerCoreService
{
    private const int MaxPreviewCharacters = 80_000;

    private readonly IOptions<AlmAutomationOptions> _options = options;
    private readonly IWebHostEnvironment _environment = environment;

    public SolutionDirectoryView GetDirectory(string? relativePath, bool useWorkbenchRoot = false)
    {
        var rootContext = GetRootContext(useWorkbenchRoot);

        var normalizedRelativePath = NormalizeRelativePath(relativePath);
        var currentPath = ResolveSolutionsPath(normalizedRelativePath, rootContext.RootPath);

        if (!Directory.Exists(currentPath))
        {
            throw new DirectoryNotFoundException($"Solution folder was not found: {currentPath}");
        }

        var directoryInfo = new DirectoryInfo(currentPath);
        var items = directoryInfo.EnumerateDirectories()
            .Select(directory => CreateDirectoryItem(directory, rootContext.RootPath))
            .Concat(directoryInfo.EnumerateFiles().Select(file => CreateFileItem(file, rootContext.RootPath)))
            .OrderBy(item => item.IsDirectory ? 0 : 1)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new SolutionDirectoryView(
            rootContext.RepositoryRoot,
            rootContext.RootPath,
            normalizedRelativePath,
            currentPath,
            BuildBreadcrumbs(normalizedRelativePath, rootContext.RootName),
            items);
    }

    public SolutionFilePreview GetFilePreview(string relativeFilePath, bool useWorkbenchRoot = false)
    {
        if (string.IsNullOrWhiteSpace(relativeFilePath))
        {
            throw new InvalidOperationException("Choose a file to preview.");
        }

        var rootContext = GetRootContext(useWorkbenchRoot);

        var normalizedRelativePath = NormalizeRelativePath(relativeFilePath);
        var fullPath = ResolveSolutionsPath(normalizedRelativePath, rootContext.RootPath);

        if (Directory.Exists(fullPath))
        {
            throw new InvalidOperationException("The selected path points to a folder, not a file.");
        }

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Solution file was not found: {fullPath}", fullPath);
        }

        var fileInfo = new FileInfo(fullPath);
        var rawContent = File.ReadAllText(fullPath);
        var isXml = string.Equals(fileInfo.Extension, ".xml", StringComparison.OrdinalIgnoreCase);
        XmlDocumentPreview? xmlPreview = null;
        var contentPreview = TruncatePreview(rawContent);

        if (isXml)
        {
            (_, xmlPreview) = GetComparableContentAndXmlPreview(rawContent, fileInfo.Extension);
            contentPreview = xmlPreview?.PrettyXml ?? contentPreview;
        }

        return new SolutionFilePreview(
            fileInfo.Name,
            normalizedRelativePath,
            fullPath,
            DescribeFileKind(normalizedRelativePath, fileInfo.Name),
            fileInfo.Length,
            fileInfo.LastWriteTimeUtc,
            isXml,
            xmlPreview,
            contentPreview);
    }

    public IReadOnlyList<SolutionCompareFile> GetCompareCandidates(string relativeFilePath, bool useWorkbenchRoot = false)
    {
        var rootContext = GetRootContext(useWorkbenchRoot);

        var normalizedRelativePath = NormalizeRelativePath(relativeFilePath);
        var fullPath = ResolveSolutionsPath(normalizedRelativePath, rootContext.RootPath);

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Solution file was not found: {fullPath}", fullPath);
        }

        var comparablePath = GetPathWithinTopLevelSolutionFolder(normalizedRelativePath);
        if (string.IsNullOrWhiteSpace(comparablePath))
        {
            return [];
        }

        return Directory.EnumerateDirectories(rootContext.RootPath)
            .Select(directoryPath => Path.Combine(
                directoryPath,
                comparablePath.Replace('/', Path.DirectorySeparatorChar)))
            .Where(candidatePath =>
                !string.Equals(candidatePath, fullPath, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(candidatePath))
            .Select(path => CreateCompareFile(new FileInfo(path), rootContext.RootPath))
            .OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public SolutionFileComparison CompareFiles(
        string leftRelativePath,
        string rightRelativePath,
        bool useWorkbenchRoot = false)
    {
        var rootContext = GetRootContext(useWorkbenchRoot);

        var leftFile = LoadComparableFile(leftRelativePath, rootContext.RootPath);
        var rightFile = LoadComparableFile(rightRelativePath, rootContext.RootPath);

        var operations = BuildDiffOperations(leftFile.Lines, rightFile.Lines);
        var rows = BuildDiffRows(operations, out var addedCount, out var removedCount, out var changedCount);
        var structuredXmlComparison = BuildStructuredXmlComparison(leftFile.XmlPreview, rightFile.XmlPreview);

        return new SolutionFileComparison(
            leftFile.File,
            rightFile.File,
            addedCount,
            removedCount,
            changedCount,
            rows,
            structuredXmlComparison);
    }

    public string? TryGetSolutionsRelativePath(string? candidatePath)
    {
        if (string.IsNullOrWhiteSpace(candidatePath))
        {
            return null;
        }

        string rootPath;
        try
        {
            rootPath = GetSolutionsRoot(GetRepositoryRoot());
        }
        catch
        {
            return null;
        }

        if (!Directory.Exists(rootPath))
        {
            return null;
        }

        var fullPath = Path.IsPathRooted(candidatePath)
            ? Path.GetFullPath(candidatePath)
            : Path.GetFullPath(Path.Combine(rootPath, candidatePath));

        if (!IsPathUnderRoot(fullPath, rootPath))
        {
            return null;
        }

        return NormalizeRelativePath(Path.GetRelativePath(rootPath, fullPath));
    }

    public string DeleteUnpackedTopLevelFolder(string relativePath)
    {
        var normalizedRelativePath = NormalizeRelativePath(relativePath);
        if (string.IsNullOrWhiteSpace(normalizedRelativePath))
        {
            throw new InvalidOperationException("Choose an unpacked solution folder to delete.");
        }

        if (SplitPath(normalizedRelativePath).Length != 1)
        {
            throw new InvalidOperationException(
                "Only top-level solution folders inside the unpacked root can be deleted from the explorer.");
        }

        var unpackedRoot = GetWorkbenchUnpackedRoot();
        EnsureRootExists(unpackedRoot, $"The unpacked solutions folder was not found: {unpackedRoot}");

        var fullPath = ResolveSolutionsPath(normalizedRelativePath, unpackedRoot);
        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"Unpacked solution folder was not found: {fullPath}");
        }

        Directory.Delete(fullPath, recursive: true);
        return normalizedRelativePath;
    }

    private string GetRepositoryRoot()
    {
        var configuredRoot = _options.Value.RepositoryRoot;

        if (string.IsNullOrWhiteSpace(configuredRoot))
        {
            throw new InvalidOperationException("Set AlmAutomation:RepositoryRoot before opening the solution explorer.");
        }

        return ResolvePath(configuredRoot, _environment.ContentRootPath);
    }

    private string GetWorkbenchUnpackedRoot()
    {
        var configuredRoot = string.IsNullOrWhiteSpace(_options.Value.UnpackedRoot)
            ? @"App_Data\Unpacked"
            : _options.Value.UnpackedRoot;

        return ResolvePath(configuredRoot, _environment.ContentRootPath);
    }

    private static string GetSolutionsRoot(string repositoryRoot) =>
        Path.Combine(repositoryRoot, "solutions");

    private ExplorerRootContext GetRootContext(bool useWorkbenchRoot)
    {
        if (useWorkbenchRoot)
        {
            var unpackedRoot = GetWorkbenchUnpackedRoot();
            EnsureRootExists(unpackedRoot, $"The unpacked solutions folder was not found: {unpackedRoot}");
            return new ExplorerRootContext(_environment.ContentRootPath, unpackedRoot, "unpacked");
        }

        var repositoryRoot = GetRepositoryRoot();
        var solutionsRoot = GetSolutionsRoot(repositoryRoot);
        EnsureRootExists(solutionsRoot, $"The solutions folder was not found under the configured repo: {solutionsRoot}");
        return new ExplorerRootContext(repositoryRoot, solutionsRoot, "solutions");
    }

    private static void EnsureRootExists(string rootPath, string missingMessage)
    {
        if (!Directory.Exists(rootPath))
        {
            throw new DirectoryNotFoundException(missingMessage);
        }
    }

    private static SolutionExplorerItem CreateDirectoryItem(DirectoryInfo directory, string solutionsRoot)
    {
        var relativePath = NormalizeRelativePath(Path.GetRelativePath(solutionsRoot, directory.FullName));
        var directChildCount = directory.EnumerateFileSystemInfos().Count();

        return new SolutionExplorerItem(
            directory.Name,
            relativePath,
            IsDirectory: true,
            DescribeDirectoryKind(relativePath, directory.Name),
            SizeBytes: null,
            LastModified: directory.LastWriteTimeUtc,
            DirectChildCount: directChildCount);
    }

    private static SolutionExplorerItem CreateFileItem(FileInfo file, string solutionsRoot)
    {
        var relativePath = NormalizeRelativePath(Path.GetRelativePath(solutionsRoot, file.FullName));

        return new SolutionExplorerItem(
            file.Name,
            relativePath,
            IsDirectory: false,
            DescribeFileKind(relativePath, file.Name),
            file.Length,
            file.LastWriteTimeUtc);
    }

    private static SolutionCompareFile CreateCompareFile(FileInfo file, string solutionsRoot)
    {
        var relativePath = NormalizeRelativePath(Path.GetRelativePath(solutionsRoot, file.FullName));

        return new SolutionCompareFile(
            file.Name,
            relativePath,
            DescribeFileKind(relativePath, file.Name),
            file.Length,
            file.LastWriteTimeUtc);
    }

    private static IReadOnlyList<SolutionBreadcrumb> BuildBreadcrumbs(string relativePath, string rootName)
    {
        var breadcrumbs = new List<SolutionBreadcrumb>
        {
            new(rootName, string.Empty)
        };

        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return breadcrumbs;
        }

        var parts = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var currentPath = new List<string>();
        foreach (var part in parts)
        {
            currentPath.Add(part);
            breadcrumbs.Add(new SolutionBreadcrumb(part, string.Join('/', currentPath)));
        }

        return breadcrumbs;
    }

    private static string ResolveSolutionsPath(string relativePath, string solutionsRoot)
    {
        var candidatePath = string.IsNullOrWhiteSpace(relativePath)
            ? solutionsRoot
            : Path.GetFullPath(Path.Combine(solutionsRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));

        if (!IsPathUnderRoot(candidatePath, solutionsRoot))
        {
            throw new InvalidOperationException("Only paths inside the configured solutions folder can be opened.");
        }

        return candidatePath;
    }

    private static bool IsPathUnderRoot(string candidatePath, string rootPath)
    {
        var relativePath = Path.GetRelativePath(rootPath, candidatePath);
        return !relativePath.StartsWith("..", StringComparison.Ordinal) &&
               !Path.IsPathRooted(relativePath);
    }

    private static string NormalizeRelativePath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var normalized = value.Trim().Replace('\\', '/').Trim('/');
        if (string.Equals(normalized, ".", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        return string.Join(
            '/',
            normalized.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static string DescribeDirectoryKind(string relativePath, string name)
    {
        var parts = SplitPath(relativePath);
        if (parts.Length == 1)
        {
            return "Solution";
        }

        if (string.Equals(name, "Entities", StringComparison.OrdinalIgnoreCase))
        {
            return "Entity folder";
        }

        if (string.Equals(name, "Other", StringComparison.OrdinalIgnoreCase))
        {
            return "Metadata folder";
        }

        if (string.Equals(name, "FormXml", StringComparison.OrdinalIgnoreCase))
        {
            return "Form folder";
        }

        if (string.Equals(name, "SavedQueries", StringComparison.OrdinalIgnoreCase))
        {
            return "View folder";
        }

        if (string.Equals(name, "CanvasApps", StringComparison.OrdinalIgnoreCase))
        {
            return "Canvas app folder";
        }

        if (parts.Length >= 3 && string.Equals(parts[^2], "Entities", StringComparison.OrdinalIgnoreCase))
        {
            return "Entity";
        }

        if (parts.Length >= 2 && string.Equals(parts[^2], "FormXml", StringComparison.OrdinalIgnoreCase))
        {
            return "Form variant";
        }

        return "Folder";
    }

    private static string DescribeFileKind(string relativePath, string name)
    {
        var normalizedPath = NormalizeRelativePath(relativePath);

        if (string.Equals(name, "Solution.xml", StringComparison.OrdinalIgnoreCase))
        {
            return "Solution manifest";
        }

        if (string.Equals(name, "Customizations.xml", StringComparison.OrdinalIgnoreCase))
        {
            return "Customization snapshot";
        }

        if (string.Equals(name, "Entity.xml", StringComparison.OrdinalIgnoreCase))
        {
            return "Entity definition";
        }

        if (string.Equals(name, "RibbonDiff.xml", StringComparison.OrdinalIgnoreCase))
        {
            return "Ribbon definition";
        }

        if (normalizedPath.Contains("/FormXml/", StringComparison.OrdinalIgnoreCase))
        {
            return "Form XML";
        }

        if (normalizedPath.Contains("/SavedQueries/", StringComparison.OrdinalIgnoreCase))
        {
            return "Saved query XML";
        }

        if (normalizedPath.Contains("/Relationships/", StringComparison.OrdinalIgnoreCase))
        {
            return "Relationship XML";
        }

        if (normalizedPath.Contains("/CanvasApps/", StringComparison.OrdinalIgnoreCase))
        {
            return "Canvas app artifact";
        }

        var extension = Path.GetExtension(name);
        return string.IsNullOrWhiteSpace(extension)
            ? "File"
            : $"{extension.TrimStart('.').ToUpperInvariant()} file";
    }

    private static XmlDocumentPreview BuildXmlPreview(string rawXml)
    {
        var document = XDocument.Parse(rawXml);
        var root = document.Root ?? throw new XmlException("The selected file has no XML root element.");
        var summary = new List<SolutionMetadataItem>
        {
            new("Root element", root.Name.LocalName),
            new("Element count", root.DescendantsAndSelf().Count().ToString("N0")),
            new("Attribute count", root.DescendantsAndSelf().Attributes().Count().ToString("N0"))
        };
        var tables = new List<XmlPreviewTable>();

        switch (root.Name.LocalName)
        {
            case "ImportExportXml" when Element(root, "SolutionManifest") is not null:
                AddSolutionPreview(root, summary, tables);
                break;

            case "Entity":
                AddEntityPreview(root, summary, tables);
                break;

            case "RibbonDiffXml":
                AddRibbonPreview(root, summary, tables);
                break;

            case "forms":
                AddFormPreview(root, summary, tables);
                break;

            case "savedqueries":
                AddSavedQueryPreview(root, summary, tables);
                break;

            default:
                AddGenericPreview(root, summary, tables);
                break;
        }

        return new XmlDocumentPreview(
            root.Name.LocalName,
            summary.Where(item => !string.IsNullOrWhiteSpace(item.Value)).ToArray(),
            tables.Where(table => table.Rows.Count > 0).ToArray(),
            TruncatePreview(FormatXml(document)));
    }

    private static void AddSolutionPreview(
        XElement root,
        ICollection<SolutionMetadataItem> summary,
        ICollection<XmlPreviewTable> tables)
    {
        var manifest = Element(root, "SolutionManifest");
        var publisher = Element(manifest, "Publisher");
        var rootComponents = Elements(Element(manifest, "RootComponents"), "RootComponent").ToArray();
        var dependencies = Elements(Element(manifest, "MissingDependencies"), "MissingDependency").ToArray();

        AddSummary(summary, "Solution name", ValueOf(manifest, "UniqueName"));
        AddSummary(summary, "Display name", FirstLocalizedName(manifest));
        AddSummary(summary, "Version", ValueOf(manifest, "Version"));
        AddSummary(summary, "Managed", ToYesNo(ValueOf(manifest, "Managed")));
        AddSummary(summary, "Publisher", ValueOf(publisher, "UniqueName"));
        AddSummary(summary, "Publisher label", FirstLocalizedName(publisher));
        AddSummary(summary, "Prefix", ValueOf(publisher, "CustomizationPrefix"));
        AddSummary(summary, "Option value prefix", ValueOf(publisher, "CustomizationOptionValuePrefix"));
        AddSummary(summary, "Root components", rootComponents.Length.ToString("N0"));
        AddSummary(summary, "Missing dependencies", dependencies.Length.ToString("N0"));

        tables.Add(CreateTable(
            "Root Components",
            ["Type", "Schema name", "Behavior"],
            rootComponents.Select(component => new[]
            {
                ValueOrDash(Attr(component, "type")),
                ValueOrDash(Attr(component, "schemaName")),
                ValueOrDash(Attr(component, "behavior"))
            })));

        tables.Add(CreateTable(
            "Missing Dependencies",
            ["Required component", "Dependent component"],
            dependencies.Select(dependency => new[]
            {
                SummarizeDependencySide(Element(dependency, "Required")),
                SummarizeDependencySide(Element(dependency, "Dependent"))
            })));
    }

    private static void AddEntityPreview(
        XElement root,
        ICollection<SolutionMetadataItem> summary,
        ICollection<XmlPreviewTable> tables)
    {
        var entity = Element(Element(root, "EntityInfo"), "entity");
        var attributes = Elements(Element(entity, "attributes"), "attribute")
            .OrderByDescending(attribute => string.Equals(ValueOf(attribute, "IsCustomField"), "1", StringComparison.Ordinal))
            .ThenBy(attribute => FirstDisplayName(attribute) ?? ValueOf(attribute, "LogicalName") ?? ValueOf(attribute, "Name") ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var customFields = attributes
            .Where(attribute => string.Equals(ValueOf(attribute, "IsCustomField"), "1", StringComparison.Ordinal))
            .ToArray();
        var systemFields = attributes.Except(customFields).ToArray();

        AddSummary(summary, "Entity name", ValueOf(root, "Name") ?? ValueOf(entity, "Name"));
        AddSummary(summary, "Display name", Attr(Element(root, "Name"), "LocalizedName") ?? FirstLocalizedName(entity));
        AddSummary(summary, "Entity set", ValueOf(entity, "EntitySetName"));
        AddSummary(summary, "Ownership", ValueOf(entity, "OwnershipTypeMask"));
        AddSummary(summary, "Attributes", attributes.Length.ToString("N0"));
        AddSummary(summary, "Custom fields", customFields.Length.ToString("N0"));

        tables.Add(CreateTable(
            "Custom Fields",
            ["Display name", "Logical name", "Type", "Required", "Custom", "Details"],
            customFields.Select(BuildAttributeRow)));

        tables.Add(CreateTable(
            "System Fields",
            ["Display name", "Logical name", "Type", "Required", "Custom", "Details"],
            systemFields.Select(BuildAttributeRow)));
    }

    private static string[] BuildAttributeRow(XElement attribute)
    {
        var details = new List<string>();
        AddDetail(details, "Format", ValueOf(attribute, "Format"));
        AddDetail(details, "MaxLength", ValueOf(attribute, "MaxLength"));
        AddDetail(details, "Lookup", ValueOf(attribute, "LookupStyle"));
        AddDetail(details, "OptionSet", Attr(Element(attribute, "optionset"), "Name"));

        return
        [
            ValueOrDash(FirstDisplayName(attribute) ?? ValueOf(attribute, "LogicalName") ?? ValueOf(attribute, "Name")),
            ValueOrDash(ValueOf(attribute, "LogicalName") ?? ValueOf(attribute, "Name")),
            ValueOrDash(ValueOf(attribute, "Type")),
            ValueOrDash(ValueOf(attribute, "RequiredLevel")),
            ToYesNo(ValueOf(attribute, "IsCustomField")),
            details.Count == 0 ? "-" : string.Join("; ", details)
        ];
    }

    private static void AddRibbonPreview(
        XElement root,
        ICollection<SolutionMetadataItem> summary,
        ICollection<XmlPreviewTable> tables)
    {
        var customActions = Descendants(root, "CustomAction").ToArray();
        var commandDefinitions = Descendants(root, "CommandDefinition").ToArray();
        var displayRules = Descendants(root, "DisplayRule").ToArray();
        var enableRules = Descendants(root, "EnableRule").ToArray();
        var locLabels = Descendants(root, "LocLabel").ToArray();

        AddSummary(summary, "Custom actions", customActions.Length.ToString("N0"));
        AddSummary(summary, "Command definitions", commandDefinitions.Length.ToString("N0"));
        AddSummary(summary, "Display rules", displayRules.Length.ToString("N0"));
        AddSummary(summary, "Enable rules", enableRules.Length.ToString("N0"));
        AddSummary(summary, "Localized labels", locLabels.Length.ToString("N0"));

        tables.Add(CreateTable(
            "Custom Actions",
            ["Id", "Location", "Command", "Sequence"],
            customActions.Select(action => new[]
            {
                ValueOrDash(Attr(action, "Id")),
                ValueOrDash(Attr(action, "Location")),
                ValueOrDash(Attr(action, "Command")),
                ValueOrDash(Attr(action, "Sequence"))
            })));

        tables.Add(CreateTable(
            "Command Definitions",
            ["Id", "Enable rules", "Display rules", "Actions"],
            commandDefinitions.Select(command => new[]
            {
                ValueOrDash(Attr(command, "Id")),
                Descendants(command, "EnableRule").Count().ToString("N0"),
                Descendants(command, "DisplayRule").Count().ToString("N0"),
                Descendants(command, "JavaScriptFunction").Count().ToString("N0")
            })));

        tables.Add(CreateTable(
            "Display Rules",
            ["Id", "Rule type"],
            displayRules.Select(rule => new[]
            {
                ValueOrDash(Attr(rule, "Id")),
                rule.Name.LocalName
            })));

        tables.Add(CreateTable(
            "Enable Rules",
            ["Id", "Rule type"],
            enableRules.Select(rule => new[]
            {
                ValueOrDash(Attr(rule, "Id")),
                rule.Name.LocalName
            })));

        tables.Add(CreateTable(
            "Localized Labels",
            ["Id", "Titles"],
            locLabels.Select(label => new[]
            {
                ValueOrDash(Attr(label, "Id")),
                string.Join(", ", Descendants(label, "Title")
                    .Select(title => Attr(title, "description"))
                    .Where(value => !string.IsNullOrWhiteSpace(value)))
            })));
    }

    private static void AddFormPreview(
        XElement root,
        ICollection<SolutionMetadataItem> summary,
        ICollection<XmlPreviewTable> tables)
    {
        var systemForm = Element(root, "systemform");
        var cells = Descendants(systemForm, "cell")
            .Where(cell => Element(cell, "control") is not null)
            .ToArray();

        AddSummary(summary, "Form name", FirstLocalizedName(systemForm));
        AddSummary(summary, "Form id", ValueOf(systemForm, "formid"));
        AddSummary(summary, "Version", ValueOf(systemForm, "IntroducedVersion"));
        AddSummary(summary, "Tabs", Descendants(systemForm, "tab").Count().ToString("N0"));
        AddSummary(summary, "Sections", Descendants(systemForm, "section").Count().ToString("N0"));
        AddSummary(summary, "Controls", cells.Length.ToString("N0"));

        tables.Add(CreateTable(
            "Form Controls",
            ["Tab", "Section", "Label", "Field", "Control id"],
            cells.Select(cell =>
            {
                var control = Element(cell, "control");
                return new[]
                {
                    ValueOrDash(GetAncestorLabel(cell, "tab")),
                    ValueOrDash(GetAncestorLabel(cell, "section")),
                    ValueOrDash(FirstLabelDescription(cell)),
                    ValueOrDash(Attr(control, "datafieldname")),
                    ValueOrDash(Attr(control, "id"))
                };
            })));
    }

    private static void AddSavedQueryPreview(
        XElement root,
        ICollection<SolutionMetadataItem> summary,
        ICollection<XmlPreviewTable> tables)
    {
        var savedQuery = Element(root, "savedquery");
        var columns = Descendants(Element(savedQuery, "layoutxml"), "cell").ToArray();
        var conditions = Descendants(Element(savedQuery, "fetchxml"), "condition").ToArray();

        AddSummary(summary, "View name", FirstLocalizedName(savedQuery));
        AddSummary(summary, "Query id", ValueOf(savedQuery, "savedqueryid"));
        AddSummary(summary, "Default view", ToYesNo(ValueOf(savedQuery, "isdefault")));
        AddSummary(summary, "Private view", ToYesNo(ValueOf(savedQuery, "isprivate")));
        AddSummary(summary, "Quick find", ToYesNo(ValueOf(savedQuery, "isquickfindquery")));
        AddSummary(summary, "Query type", ValueOf(savedQuery, "querytype"));
        AddSummary(summary, "Visible columns", columns.Length.ToString("N0"));
        AddSummary(summary, "Filter conditions", conditions.Length.ToString("N0"));

        tables.Add(CreateTable(
            "View Columns",
            ["Field", "Width"],
            columns.Select(column => new[]
            {
                ValueOrDash(Attr(column, "name")),
                ValueOrDash(Attr(column, "width"))
            })));

        tables.Add(CreateTable(
            "Fetch Conditions",
            ["Attribute", "Operator", "Value"],
            conditions.Select(condition => new[]
            {
                ValueOrDash(Attr(condition, "attribute")),
                ValueOrDash(Attr(condition, "operator")),
                ValueOrDash(Attr(condition, "value"))
            })));
    }

    private static void AddGenericPreview(
        XElement root,
        ICollection<SolutionMetadataItem> summary,
        ICollection<XmlPreviewTable> tables)
    {
        var topLevelElements = root.Elements().ToArray();
        AddSummary(summary, "Top-level sections", topLevelElements.Length.ToString("N0"));

        tables.Add(CreateTable(
            "Top-level Sections",
            ["Element", "Children", "Attributes", "Preview"],
            topLevelElements.Select(element => new[]
            {
                element.Name.LocalName,
                element.Elements().Count().ToString("N0"),
                SummarizeAttributes(element),
                SummarizeElement(element)
            })));
    }

    private static XmlPreviewTable CreateTable(
        string title,
        IReadOnlyList<string> columns,
        IEnumerable<string[]> rows)
    {
        return new XmlPreviewTable(
            title,
            columns,
            rows.Select(row => new XmlPreviewRow(row)).ToArray());
    }

    private static void AddSummary(ICollection<SolutionMetadataItem> summary, string label, string? value)
    {
        var normalizedValue = value?.Trim();
        if (!string.IsNullOrWhiteSpace(normalizedValue))
        {
            summary.Add(new SolutionMetadataItem(label, normalizedValue));
        }
    }

    private static XmlStructuredComparison? BuildStructuredXmlComparison(
        XmlDocumentPreview? leftPreview,
        XmlDocumentPreview? rightPreview)
    {
        if (leftPreview is null || rightPreview is null)
        {
            return null;
        }

        return new XmlStructuredComparison(
            BuildStructuredSummaryDifferences(leftPreview, rightPreview),
            BuildStructuredTableDifferences(leftPreview, rightPreview));
    }

    private static IReadOnlyList<XmlStructuredSummaryDifference> BuildStructuredSummaryDifferences(
        XmlDocumentPreview leftPreview,
        XmlDocumentPreview rightPreview)
    {
        var leftValues = leftPreview.Summary.ToDictionary(item => item.Label, item => item.Value, StringComparer.OrdinalIgnoreCase);
        var rightValues = rightPreview.Summary.ToDictionary(item => item.Label, item => item.Value, StringComparer.OrdinalIgnoreCase);
        var labels = leftPreview.Summary
            .Select(item => item.Label)
            .Concat(rightPreview.Summary.Select(item => item.Label))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        var differences = new List<XmlStructuredSummaryDifference>();
        foreach (var label in labels)
        {
            leftValues.TryGetValue(label, out var leftValue);
            rightValues.TryGetValue(label, out var rightValue);

            if (string.Equals(leftValue, rightValue, StringComparison.Ordinal))
            {
                continue;
            }

            differences.Add(new XmlStructuredSummaryDifference(
                label,
                leftValue ?? string.Empty,
                GetStructuredXmlDiffKind(leftValue, isRightSide: false),
                rightValue ?? string.Empty,
                GetStructuredXmlDiffKind(rightValue, isRightSide: true)));
        }

        return differences;
    }

    private static IReadOnlyList<XmlStructuredTableDifference> BuildStructuredTableDifferences(
        XmlDocumentPreview leftPreview,
        XmlDocumentPreview rightPreview)
    {
        var leftTables = leftPreview.Tables.ToDictionary(table => table.Title, StringComparer.OrdinalIgnoreCase);
        var rightTables = rightPreview.Tables.ToDictionary(table => table.Title, StringComparer.OrdinalIgnoreCase);
        var titles = leftPreview.Tables
            .Select(table => table.Title)
            .Concat(rightPreview.Tables.Select(table => table.Title))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        var differences = new List<XmlStructuredTableDifference>();
        foreach (var title in titles)
        {
            leftTables.TryGetValue(title, out var leftTable);
            rightTables.TryGetValue(title, out var rightTable);

            var difference = BuildStructuredTableDifference(leftTable, rightTable);
            if (difference.HasDifferences)
            {
                differences.Add(difference);
            }
        }

        return differences;
    }

    private static XmlStructuredTableDifference BuildStructuredTableDifference(
        XmlPreviewTable? leftTable,
        XmlPreviewTable? rightTable)
    {
        var leftColumns = leftTable?.Columns ?? [];
        var rightColumns = rightTable?.Columns ?? [];
        var columnsChanged = !leftColumns.SequenceEqual(rightColumns, StringComparer.Ordinal);

        return new XmlStructuredTableDifference(
            leftTable?.Title ?? rightTable?.Title ?? "XML table",
            leftColumns,
            rightColumns,
            columnsChanged,
            BuildStructuredTableRows(leftTable, rightTable));
    }

    private static IReadOnlyList<XmlStructuredTableDifferenceRow> BuildStructuredTableRows(
        XmlPreviewTable? leftTable,
        XmlPreviewTable? rightTable)
    {
        var leftRows = leftTable?.Rows ?? [];
        var rightRows = rightTable?.Rows ?? [];

        if (leftRows.Count == 0 && rightRows.Count == 0)
        {
            return [];
        }

        if (leftRows.Count == 0)
        {
            return rightRows
                .Select(row => new XmlStructuredTableDifferenceRow(
                    [],
                    SolutionDiffCellKind.Empty,
                    BuildStructuredRowValues(rightTable!.Columns, row),
                    SolutionDiffCellKind.Added))
                .ToArray();
        }

        if (rightRows.Count == 0)
        {
            return leftRows
                .Select(row => new XmlStructuredTableDifferenceRow(
                    BuildStructuredRowValues(leftTable!.Columns, row),
                    SolutionDiffCellKind.Removed,
                    [],
                    SolutionDiffCellKind.Empty))
                .ToArray();
        }

        var leftKeys = leftRows.Select(NormalizeXmlPreviewRow).ToArray();
        var rightKeys = rightRows.Select(NormalizeXmlPreviewRow).ToArray();
        var operations = BuildDiffOperations(leftKeys, rightKeys);

        return BuildStructuredTableRows(
            operations,
            leftTable!.Columns,
            leftRows,
            rightTable!.Columns,
            rightRows);
    }

    private static IReadOnlyList<XmlStructuredTableDifferenceRow> BuildStructuredTableRows(
        IReadOnlyList<DiffOperation> operations,
        IReadOnlyList<string> leftColumns,
        IReadOnlyList<XmlPreviewRow> leftRows,
        IReadOnlyList<string> rightColumns,
        IReadOnlyList<XmlPreviewRow> rightRows)
    {
        var rows = new List<XmlStructuredTableDifferenceRow>();
        var index = 0;

        while (index < operations.Count)
        {
            if (operations[index].Kind == DiffOperationKind.Equal)
            {
                index++;
                continue;
            }

            var removedRows = new List<DiffOperation>();
            var addedRows = new List<DiffOperation>();

            while (index < operations.Count && operations[index].Kind != DiffOperationKind.Equal)
            {
                if (operations[index].Kind == DiffOperationKind.Delete)
                {
                    removedRows.Add(operations[index]);
                }
                else
                {
                    addedRows.Add(operations[index]);
                }

                index++;
            }

            var pairedRows = Math.Min(removedRows.Count, addedRows.Count);
            for (var i = 0; i < pairedRows; i++)
            {
                rows.Add(new XmlStructuredTableDifferenceRow(
                    BuildStructuredRowValues(leftColumns, leftRows[removedRows[i].LeftLineNumber!.Value - 1]),
                    SolutionDiffCellKind.Removed,
                    BuildStructuredRowValues(rightColumns, rightRows[addedRows[i].RightLineNumber!.Value - 1]),
                    SolutionDiffCellKind.Added));
            }

            for (var i = pairedRows; i < removedRows.Count; i++)
            {
                rows.Add(new XmlStructuredTableDifferenceRow(
                    BuildStructuredRowValues(leftColumns, leftRows[removedRows[i].LeftLineNumber!.Value - 1]),
                    SolutionDiffCellKind.Removed,
                    [],
                    SolutionDiffCellKind.Empty));
            }

            for (var i = pairedRows; i < addedRows.Count; i++)
            {
                rows.Add(new XmlStructuredTableDifferenceRow(
                    [],
                    SolutionDiffCellKind.Empty,
                    BuildStructuredRowValues(rightColumns, rightRows[addedRows[i].RightLineNumber!.Value - 1]),
                    SolutionDiffCellKind.Added));
            }
        }

        return rows;
    }

    private static IReadOnlyList<SolutionMetadataItem> BuildStructuredRowValues(
        IReadOnlyList<string> columns,
        XmlPreviewRow row)
    {
        var fieldCount = Math.Max(columns.Count, row.Cells.Count);
        var values = new List<SolutionMetadataItem>(fieldCount);

        for (var index = 0; index < fieldCount; index++)
        {
            var label = index < columns.Count ? columns[index] : $"Column {index + 1}";
            var value = index < row.Cells.Count ? row.Cells[index] : "-";
            values.Add(new SolutionMetadataItem(label, ValueOrDash(value)));
        }

        return values;
    }

    private static string NormalizeXmlPreviewRow(XmlPreviewRow row) =>
        string.Join("", row.Cells.Select(cell => cell.Trim()));

    private static SolutionDiffCellKind GetStructuredXmlDiffKind(string? value, bool isRightSide) =>
        string.IsNullOrWhiteSpace(value)
            ? SolutionDiffCellKind.Empty
            : isRightSide
                ? SolutionDiffCellKind.Added
                : SolutionDiffCellKind.Removed;

    private static string SummarizeDependencySide(XElement? element)
    {
        if (element is null)
        {
            return "-";
        }

        var type = Attr(element, "type");
        var schemaName = Attr(element, "schemaName");
        var displayName = Attr(element, "displayName");
        var pieces = new[]
        {
            schemaName,
            displayName,
            type is null ? null : $"type {type}"
        };

        return JoinNonEmpty(pieces);
    }

    private static string GetAncestorLabel(XElement element, string ancestorName)
    {
        var ancestor = element.Ancestors().FirstOrDefault(candidate => HasLocalName(candidate, ancestorName));
        return ancestor is null
            ? "-"
            : FirstLabelDescription(ancestor) ?? Attr(ancestor, "id") ?? ancestor.Name.LocalName;
    }

    private static string SummarizeAttributes(XElement element)
    {
        var attributes = element.Attributes()
            .Select(attribute => $"{attribute.Name.LocalName}={attribute.Value}")
            .ToArray();

        return attributes.Length == 0 ? "-" : string.Join(", ", attributes);
    }

    private static string SummarizeElement(XElement element)
    {
        if (!element.HasElements)
        {
            return ValueOrDash(element.Value.Trim());
        }

        var childNames = element.Elements()
            .Select(child => child.Name.LocalName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(6)
            .ToArray();

        return childNames.Length == 0 ? "-" : string.Join(", ", childNames);
    }

    private static string FormatXml(XDocument document)
    {
        var builder = new StringBuilder();
        var settings = new XmlWriterSettings
        {
            Indent = true,
            OmitXmlDeclaration = false,
            NewLineOnAttributes = false
        };

        using var writer = XmlWriter.Create(builder, settings);
        document.Save(writer);
        writer.Flush();
        return builder.ToString();
    }

    private static ComparableFileData LoadComparableFile(string relativePath, string solutionsRoot)
    {
        var normalizedRelativePath = NormalizeRelativePath(relativePath);
        var fullPath = ResolveSolutionsPath(normalizedRelativePath, solutionsRoot);

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Solution file was not found: {fullPath}", fullPath);
        }

        var file = new FileInfo(fullPath);
        var rawContent = File.ReadAllText(fullPath);
        var (comparableContent, xmlPreview) = GetComparableContentAndXmlPreview(rawContent, file.Extension);

        return new ComparableFileData(
            CreateCompareFile(file, solutionsRoot),
            SplitLinesForDiff(comparableContent),
            xmlPreview);
    }

    private static (string ComparableContent, XmlDocumentPreview? XmlPreview) GetComparableContentAndXmlPreview(
        string rawContent,
        string extension)
    {
        if (!string.Equals(extension, ".xml", StringComparison.OrdinalIgnoreCase))
        {
            return (rawContent, null);
        }

        try
        {
            var xmlPreview = BuildXmlPreview(rawContent);
            return (xmlPreview.PrettyXml, xmlPreview);
        }
        catch (XmlException ex)
        {
            var xmlPreview = new XmlDocumentPreview(
                "InvalidXml",
                [new SolutionMetadataItem("Parse status", $"The XML could not be parsed: {ex.Message}")],
                [],
                TruncatePreview(rawContent));

            return (rawContent, xmlPreview);
        }
    }

    private static IReadOnlyList<SolutionDiffRow> BuildDiffRows(
        IReadOnlyList<DiffOperation> operations,
        out int addedCount,
        out int removedCount,
        out int changedCount)
    {
        var rows = new List<SolutionDiffRow>();
        addedCount = 0;
        removedCount = 0;
        changedCount = 0;

        var index = 0;
        while (index < operations.Count)
        {
            if (operations[index].Kind == DiffOperationKind.Equal)
            {
                rows.Add(new SolutionDiffRow(
                    operations[index].LeftLineNumber,
                    operations[index].LeftText,
                    SolutionDiffCellKind.Unchanged,
                    operations[index].RightLineNumber,
                    operations[index].RightText,
                    SolutionDiffCellKind.Unchanged));
                index++;
                continue;
            }

            var removedRows = new List<DiffOperation>();
            var addedRows = new List<DiffOperation>();

            while (index < operations.Count && operations[index].Kind != DiffOperationKind.Equal)
            {
                if (operations[index].Kind == DiffOperationKind.Delete)
                {
                    removedRows.Add(operations[index]);
                }
                else
                {
                    addedRows.Add(operations[index]);
                }

                index++;
            }

            var pairedRows = Math.Min(removedRows.Count, addedRows.Count);
            for (var i = 0; i < pairedRows; i++)
            {
                rows.Add(new SolutionDiffRow(
                    removedRows[i].LeftLineNumber,
                    removedRows[i].LeftText,
                    SolutionDiffCellKind.Removed,
                    addedRows[i].RightLineNumber,
                    addedRows[i].RightText,
                    SolutionDiffCellKind.Added));
                changedCount++;
            }

            for (var i = pairedRows; i < removedRows.Count; i++)
            {
                rows.Add(new SolutionDiffRow(
                    removedRows[i].LeftLineNumber,
                    removedRows[i].LeftText,
                    SolutionDiffCellKind.Removed,
                    null,
                    string.Empty,
                    SolutionDiffCellKind.Empty));
                removedCount++;
            }

            for (var i = pairedRows; i < addedRows.Count; i++)
            {
                rows.Add(new SolutionDiffRow(
                    null,
                    string.Empty,
                    SolutionDiffCellKind.Empty,
                    addedRows[i].RightLineNumber,
                    addedRows[i].RightText,
                    SolutionDiffCellKind.Added));
                addedCount++;
            }
        }

        return rows;
    }

    private static IReadOnlyList<DiffOperation> BuildDiffOperations(
        IReadOnlyList<string> leftLines,
        IReadOnlyList<string> rightLines)
    {
        var leftCount = leftLines.Count;
        var rightCount = rightLines.Count;
        var lcs = new int[leftCount + 1, rightCount + 1];

        for (var leftIndex = leftCount - 1; leftIndex >= 0; leftIndex--)
        {
            for (var rightIndex = rightCount - 1; rightIndex >= 0; rightIndex--)
            {
                lcs[leftIndex, rightIndex] =
                    string.Equals(leftLines[leftIndex], rightLines[rightIndex], StringComparison.Ordinal)
                        ? lcs[leftIndex + 1, rightIndex + 1] + 1
                        : Math.Max(lcs[leftIndex + 1, rightIndex], lcs[leftIndex, rightIndex + 1]);
            }
        }

        var operations = new List<DiffOperation>();
        var currentLeftIndex = 0;
        var currentRightIndex = 0;
        var currentLeftLineNumber = 1;
        var currentRightLineNumber = 1;

        while (currentLeftIndex < leftCount && currentRightIndex < rightCount)
        {
            if (string.Equals(leftLines[currentLeftIndex], rightLines[currentRightIndex], StringComparison.Ordinal))
            {
                operations.Add(new DiffOperation(
                    DiffOperationKind.Equal,
                    currentLeftLineNumber,
                    leftLines[currentLeftIndex],
                    currentRightLineNumber,
                    rightLines[currentRightIndex]));
                currentLeftIndex++;
                currentRightIndex++;
                currentLeftLineNumber++;
                currentRightLineNumber++;
            }
            else if (lcs[currentLeftIndex + 1, currentRightIndex] >= lcs[currentLeftIndex, currentRightIndex + 1])
            {
                operations.Add(new DiffOperation(
                    DiffOperationKind.Delete,
                    currentLeftLineNumber,
                    leftLines[currentLeftIndex],
                    null,
                    string.Empty));
                currentLeftIndex++;
                currentLeftLineNumber++;
            }
            else
            {
                operations.Add(new DiffOperation(
                    DiffOperationKind.Insert,
                    null,
                    string.Empty,
                    currentRightLineNumber,
                    rightLines[currentRightIndex]));
                currentRightIndex++;
                currentRightLineNumber++;
            }
        }

        while (currentLeftIndex < leftCount)
        {
            operations.Add(new DiffOperation(
                DiffOperationKind.Delete,
                currentLeftLineNumber,
                leftLines[currentLeftIndex],
                null,
                string.Empty));
            currentLeftIndex++;
            currentLeftLineNumber++;
        }

        while (currentRightIndex < rightCount)
        {
            operations.Add(new DiffOperation(
                DiffOperationKind.Insert,
                null,
                string.Empty,
                currentRightLineNumber,
                rightLines[currentRightIndex]));
            currentRightIndex++;
            currentRightLineNumber++;
        }

        return operations;
    }

    private static string TruncatePreview(string content)
    {
        if (content.Length <= MaxPreviewCharacters)
        {
            return content;
        }

        return $"{content[..MaxPreviewCharacters]}{Environment.NewLine}{Environment.NewLine}[Preview truncated after {MaxPreviewCharacters:N0} characters]";
    }

    private static IEnumerable<XElement> Descendants(XContainer? parent, string localName) =>
        parent?.Descendants().Where(element => HasLocalName(element, localName)) ??
        [];

    private static XElement? Element(XContainer? parent, string localName) =>
        parent?.Elements().FirstOrDefault(element => HasLocalName(element, localName));

    private static IEnumerable<XElement> Elements(XContainer? parent, string localName) =>
        parent?.Elements().Where(element => HasLocalName(element, localName)) ??
        [];

    private static bool HasLocalName(XElement element, string localName) =>
        string.Equals(element.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase);

    private static string? ValueOf(XContainer? parent, string localName) =>
        TrimToNull(Element(parent, localName)?.Value);

    private static string? Attr(XElement? element, string attributeName) =>
        TrimToNull(element?.Attribute(attributeName)?.Value);

    private static string? FirstLocalizedName(XContainer? parent) =>
        Attr(Element(Element(parent, "LocalizedNames"), "LocalizedName"), "description");

    private static string? FirstDisplayName(XContainer? parent) =>
        Attr(Element(Element(parent, "displaynames"), "displayname"), "description");

    private static string? FirstLabelDescription(XContainer? parent) =>
        Attr(Element(Element(parent, "labels"), "label"), "description");

    private static string ValueOrDash(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();

    private static string ToYesNo(string? value) =>
        value switch
        {
            "1" => "Yes",
            "0" => "No",
            _ => ValueOrDash(value)
        };

    private static void AddDetail(ICollection<string> parts, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parts.Add($"{label}: {value.Trim()}");
        }
    }

    private static string JoinNonEmpty(IEnumerable<string?> pieces)
    {
        var values = pieces.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value!.Trim()).ToArray();
        return values.Length == 0 ? "-" : string.Join(" | ", values);
    }

    private static string? TrimToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string[] SplitPath(string relativePath) =>
        string.IsNullOrWhiteSpace(relativePath)
            ? []
            : relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string? GetPathWithinTopLevelSolutionFolder(string relativePath)
    {
        var parts = SplitPath(relativePath);
        return parts.Length <= 1
            ? null
            : string.Join('/', parts.Skip(1));
    }

    private static string[] SplitLinesForDiff(string content) =>
        string.IsNullOrEmpty(content)
            ? []
            : content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', StringSplitOptions.None);

    private static string ResolvePath(string path, string basePath)
    {
        if (Path.IsPathRooted(path))
        {
            return path;
        }

        return Path.GetFullPath(Path.Combine(basePath, path));
    }

    private readonly record struct ComparableFileData(
        SolutionCompareFile File,
        string[] Lines,
        XmlDocumentPreview? XmlPreview);

    private readonly record struct ExplorerRootContext(
        string RepositoryRoot,
        string RootPath,
        string RootName);

    private readonly record struct DiffOperation(
        DiffOperationKind Kind,
        int? LeftLineNumber,
        string LeftText,
        int? RightLineNumber,
        string RightText);

    private enum DiffOperationKind
    {
        Equal,
        Delete,
        Insert
    }
}

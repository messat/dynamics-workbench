using Dynamics365Workbench.Models;
using Dynamics365Workbench.Services.SolutionPack;
using MudBlazor;

namespace Dynamics365Workbench.Services.SolutionExplorer;

public sealed class SolutionExplorerStateService : ISolutionExplorerStateService
{
    private readonly ISolutionExplorerCoreService _explorerService;
    private readonly ISolutionPackService _packService;

    private SolutionDirectoryView? _directory;
    private SolutionFilePreview? _selectedFile;
    private string? _error;
    private bool _isPacking;
    private SolutionPackResult? _packResult;
    private readonly List<AlmLogLineEvent> _packLogLines = [];
    private bool _isFilteringPackSolutionFolderList;
    private IReadOnlyList<SolutionCompareFile> _compareCandidates = [];
    private SolutionFileComparison? _comparison;
    private string? _comparisonError;
    private string? _deletingFolderPath;
    private string? _previousSelectedFilePath;
    private bool _useWorkbenchSource;

    private const string DefaultPackPackageType = "Unmanaged";

    public SolutionDirectoryView? Directory => _directory;
    public SolutionFilePreview? SelectedFile => _selectedFile;
    public string? Error => _error;
    public bool IsPacking => _isPacking;
    public SolutionPackResult? PackResult => _packResult;
    public IReadOnlyList<AlmLogLineEvent> PackLogLines => _packLogLines.AsReadOnly();
    public bool PackLogPanelExpanded { get; set; } = true;
    public IReadOnlyList<SolutionCompareFile> CompareCandidates => _compareCandidates;
    public string? SelectedCompareFilePath { get; set; }
    public SolutionFileComparison? Comparison => _comparison;
    public string? ComparisonError => _comparisonError;
    public bool IsComparisonExpanded { get; set; }

    public SolutionExplorerStateService(
        ISolutionExplorerCoreService explorerService,
        ISolutionPackService packService)
    {
        _explorerService = explorerService;
        _packService = packService;
    }

    public void LoadExplorerState(string? folder, string? file, bool useWorkbenchSource)
    {
        _previousSelectedFilePath = _selectedFile?.RelativePath;
        _useWorkbenchSource = useWorkbenchSource;
        _error = null;
        _directory = null;
        _selectedFile = null;

        try
        {
            var requestedFolder = NormalizeQueryPath(!string.IsNullOrWhiteSpace(folder) ? folder : GetParentPath(file));
            _directory = _explorerService.GetDirectory(requestedFolder, useWorkbenchSource);

            if (!string.IsNullOrWhiteSpace(file))
            {
                _selectedFile = _explorerService.GetFilePreview(file, useWorkbenchSource);
                var fileFolder = GetParentPath(_selectedFile.RelativePath);
                if (!string.Equals(fileFolder, _directory.CurrentRelativePath, StringComparison.OrdinalIgnoreCase))
                {
                    _directory = _explorerService.GetDirectory(fileFolder, useWorkbenchSource);
                }
            }

            InitializeComparisonState();
        }
        catch (Exception ex)
        {
            ClearComparisonState();
            _error = ex.Message;
        }
    }

    public async Task RefreshCurrentViewAsync()
    {
        LoadExplorerState(
            _directory?.CurrentRelativePath,
            _selectedFile?.RelativePath,
            _useWorkbenchSource);
        await Task.CompletedTask;
    }

    public async Task RunPackSolutionAsync(string solutionRelativePath, IProgress<AlmLogLineEvent>? logProgress)
    {
        if (_isPacking || !CanPackSolutionPath(solutionRelativePath))
        {
            return;
        }

        var normalizedSolutionPath = NormalizeQueryPath(solutionRelativePath);
        _isPacking = true;
        _packResult = null;
        _packLogLines.Clear();
        _isFilteringPackSolutionFolderList = false;

        try
        {
            var internalLogProgress = new Progress<AlmLogLineEvent>(e =>
            {
                if (!ShouldHidePackLogLine(e.Line))
                {
                    _packLogLines.Add(e);
                }
                logProgress?.Report(e);
            });

            _packResult = await _packService.PackSolutionAsync(
                normalizedSolutionPath,
                DefaultPackPackageType,
                internalLogProgress);
        }
        catch (Exception ex)
        {
            _packLogLines.Add(new AlmLogLineEvent(ex.Message, FromErrorStream: true));
            _packResult = new SolutionPackResult(
                false,
                -1,
                GetTopLevelFolderName(normalizedSolutionPath),
                DefaultPackPackageType,
                _directory?.RepositoryRoot ?? string.Empty,
                string.Empty,
                null,
                string.Empty,
                ex.Message);
        }
        finally
        {
            _isPacking = false;
        }
    }

    public void RunComparison()
    {
        if (_selectedFile is null || _compareCandidates.Count == 0 || string.IsNullOrWhiteSpace(SelectedCompareFilePath))
        {
            return;
        }

        _comparisonError = null;

        try
        {
            _comparison = _explorerService.CompareFiles(_selectedFile.RelativePath, SelectedCompareFilePath, _useWorkbenchSource);
        }
        catch (Exception ex)
        {
            _comparison = null;
            _comparisonError = ex.Message;
        }
    }

    public async Task DeleteUnpackedFolderAsync(SolutionExplorerItem item)
    {
        if (!CanDeleteUnpackedRootFolder(item) || _deletingFolderPath is not null)
        {
            return;
        }

        _error = null;
        _deletingFolderPath = item.RelativePath;

        try
        {
            _explorerService.DeleteUnpackedTopLevelFolder(item.RelativePath);
            await RefreshCurrentViewAsync();
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _deletingFolderPath = null;
        }
    }

    public void OpenFolder(string? relativePath, Action<string> navigate)
    {
        var href = BuildExplorerHref(relativePath, null, _useWorkbenchSource);
        navigate(href);
    }

    public void OpenItem(SolutionExplorerItem item, Action<string> navigate, bool useWorkbenchSource)
    {
        if (item.IsDirectory)
        {
            OpenFolder(item.RelativePath, navigate);
            return;
        }

        var folder = GetParentPath(item.RelativePath);
        var href = BuildExplorerHref(folder, item.RelativePath, useWorkbenchSource);
        navigate(href);
    }

    public void ToggleComparisonExpanded() => IsComparisonExpanded = !IsComparisonExpanded;

    public int GetFolderCount() => _directory?.Items.Count(item => item.IsDirectory) ?? 0;
    public int GetFileCount() => _directory?.Items.Count(item => !item.IsDirectory) ?? 0;
    public int GetXmlFileCount() => _directory?.Items.Count(item => !item.IsDirectory && IsXmlFile(item.Name)) ?? 0;

    public IReadOnlyList<SolutionExplorerItem> GetCurrentFolderXmlFiles() =>
        _directory?.Items
            .Where(item => !item.IsDirectory && IsXmlFile(item.Name))
            .Take(8)
            .ToArray() ?? [];

    public IReadOnlyList<SolutionExplorerItem> GetTopLevelSolutionFolders() =>
        ShowPackPanel(_useWorkbenchSource)
            ? _directory?.Items.Where(item => item.IsDirectory).ToArray() ?? []
            : [];

    public string GetCurrentFolderLabel(string rootFolderName) =>
        _directory is null || string.IsNullOrWhiteSpace(_directory.CurrentRelativePath)
            ? rootFolderName
            : _directory.CurrentRelativePath;

    public bool IsExplorerRoot() =>
        _directory is not null && string.IsNullOrWhiteSpace(_directory.CurrentRelativePath);

    public bool ShowPackPanel(bool useWorkbenchSource) => !useWorkbenchSource && IsExplorerRoot();

    public string GetItemIcon(SolutionExplorerItem item)
    {
        if (item.IsDirectory)
        {
            return item.Kind switch
            {
                "Solution" => Icons.Material.Filled.FolderSpecial,
                "Entity folder" or "Entity" => Icons.Material.Filled.Dataset,
                "Metadata folder" => Icons.Material.Filled.Inventory2,
                "Form folder" or "Form variant" => Icons.Material.Filled.ViewQuilt,
                "View folder" => Icons.Material.Filled.TableRows,
                _ => Icons.Material.Filled.Folder
            };
        }

        return item.Kind switch
        {
            "Solution manifest" => Icons.Material.Filled.Summarize,
            "Entity definition" => Icons.Material.Filled.TableChart,
            "Ribbon definition" => Icons.Material.Filled.Tune,
            "Form XML" => Icons.Material.Filled.ViewSidebar,
            "Saved query XML" => Icons.Material.Filled.FilterList,
            "Customization snapshot" => Icons.Material.Filled.Schema,
            _ when IsXmlFile(item.Name) => Icons.Material.Filled.Code,
            _ when string.Equals(Path.GetExtension(item.Name), ".json", StringComparison.OrdinalIgnoreCase) => Icons.Material.Filled.DataObject,
            _ => Icons.Material.Filled.Description
        };
    }

    public Severity GetPackAlertSeverity() =>
        _isPacking
            ? Severity.Info
            : _packResult?.Success == true
                ? Severity.Success
                : Severity.Error;

    private void InitializeComparisonState()
    {
        if (_selectedFile is null)
        {
            ClearComparisonState();
            return;
        }

        if (!string.Equals(_previousSelectedFilePath, _selectedFile.RelativePath, StringComparison.OrdinalIgnoreCase))
        {
            _comparison = null;
            _comparisonError = null;
            SelectedCompareFilePath = null;
        }

        _compareCandidates = _explorerService.GetCompareCandidates(_selectedFile.RelativePath, _useWorkbenchSource);

        if (_compareCandidates.Count == 0)
        {
            SelectedCompareFilePath = null;
            _comparison = null;
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedCompareFilePath) ||
            !_compareCandidates.Any(candidate =>
                string.Equals(candidate.RelativePath, SelectedCompareFilePath, StringComparison.OrdinalIgnoreCase)))
        {
            SelectedCompareFilePath = _compareCandidates.First().RelativePath;
        }

        if (_comparison is not null &&
            (!string.Equals(_comparison.LeftFile.RelativePath, _selectedFile.RelativePath, StringComparison.OrdinalIgnoreCase) ||
             !string.Equals(_comparison.RightFile.RelativePath, SelectedCompareFilePath, StringComparison.OrdinalIgnoreCase)))
        {
            _comparison = null;
        }
    }

    private void ClearComparisonState()
    {
        _compareCandidates = [];
        SelectedCompareFilePath = null;
        _comparison = null;
        _comparisonError = null;
        IsComparisonExpanded = false;
    }

    private bool CanPackSolutionPath(string? relativePath)
    {
        if (!ShowPackPanel(_useWorkbenchSource))
        {
            return false;
        }

        var normalizedPath = NormalizeQueryPath(relativePath);
        return !string.IsNullOrWhiteSpace(normalizedPath) &&
               !normalizedPath.Contains('/') &&
               GetTopLevelSolutionFolders().Any(folder =>
                   string.Equals(folder.RelativePath, normalizedPath, StringComparison.OrdinalIgnoreCase));
    }

    private bool CanDeleteUnpackedRootFolder(SolutionExplorerItem item) =>
        _useWorkbenchSource && IsExplorerRoot() && item.IsDirectory;

    private bool ShouldHidePackLogLine(string line)
    {
        var trimmed = line.Trim();

        if (_isFilteringPackSolutionFolderList)
        {
            if (trimmed.Length == 0 ||
                trimmed.StartsWith("Available solution folders:", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("Enter the number of the solution folder to pack", StringComparison.OrdinalIgnoreCase) ||
                IsNumberedListLine(trimmed) ||
                IsNumericOnlyLine(trimmed))
            {
                return true;
            }

            _isFilteringPackSolutionFolderList = false;
        }

        if (trimmed.StartsWith("Available solution folders:", StringComparison.OrdinalIgnoreCase))
        {
            _isFilteringPackSolutionFolderList = true;
            return true;
        }

        return false;
    }

    private static string NormalizeQueryPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return string.Join(
            '/',
            value.Trim().Replace('\\', '/').Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static string GetParentPath(string? relativePath)
    {
        var normalized = NormalizeQueryPath(relativePath);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return string.Empty;
        }

        var lastSlashIndex = normalized.LastIndexOf('/');
        return lastSlashIndex < 0 ? string.Empty : normalized[..lastSlashIndex];
    }

    private static string BuildExplorerHref(string? folder, string? file, bool useWorkbenchSource)
    {
        var queryParts = new List<string>();
        var normalizedFolder = NormalizeQueryPath(folder);
        var normalizedFile = NormalizeQueryPath(file);

        if (useWorkbenchSource)
        {
            queryParts.Add("source=workbench");
        }

        if (!string.IsNullOrWhiteSpace(normalizedFolder))
        {
            queryParts.Add($"folder={Uri.EscapeDataString(normalizedFolder)}");
        }

        if (!string.IsNullOrWhiteSpace(normalizedFile))
        {
            queryParts.Add($"file={Uri.EscapeDataString(normalizedFile)}");
        }

        return queryParts.Count == 0
            ? "/solution-explorer"
            : $"/solution-explorer?{string.Join("&", queryParts)}";
    }

    private static string GetTopLevelFolderName(string? relativePath)
    {
        var normalized = NormalizeQueryPath(relativePath);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return "Unknown solution";
        }

        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 0 ? "Unknown solution" : parts[^1];
    }

    private static bool IsXmlFile(string fileName) =>
        string.Equals(Path.GetExtension(fileName), ".xml", StringComparison.OrdinalIgnoreCase);

    private static bool IsNumberedListLine(string line)
    {
        var dotIndex = line.IndexOf('.');
        if (dotIndex <= 0 || dotIndex >= line.Length - 1)
        {
            return false;
        }

        return line[..dotIndex].All(char.IsDigit) && char.IsWhiteSpace(line[dotIndex + 1]);
    }

    private static bool IsNumericOnlyLine(string line) =>
        line.Length > 0 && line.All(char.IsDigit);
}

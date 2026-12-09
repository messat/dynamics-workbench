namespace Dynamics365Workbench.Models;

public sealed record SolutionDirectoryView(
    string RepositoryRoot,
    string SolutionsRoot,
    string CurrentRelativePath,
    string CurrentAbsolutePath,
    IReadOnlyList<SolutionBreadcrumb> Breadcrumbs,
    IReadOnlyList<SolutionExplorerItem> Items);

public sealed record SolutionBreadcrumb(string Name, string RelativePath);

public sealed record SolutionExplorerItem(
    string Name,
    string RelativePath,
    bool IsDirectory,
    string Kind,
    long? SizeBytes,
    DateTimeOffset LastModified,
    int? DirectChildCount = null);

public sealed record SolutionFilePreview(
    string Name,
    string RelativePath,
    string AbsolutePath,
    string Kind,
    long SizeBytes,
    DateTimeOffset LastModified,
    bool IsXml,
    XmlDocumentPreview? XmlPreview,
    string ContentPreview);

public sealed record XmlDocumentPreview(
    string RootName,
    IReadOnlyList<SolutionMetadataItem> Summary,
    IReadOnlyList<XmlPreviewTable> Tables,
    string PrettyXml);

public sealed record SolutionPackResult(
    bool Success,
    int ExitCode,
    string SolutionName,
    string PackageType,
    string RepositoryRoot,
    string ScriptPath,
    string? OutputZipPath,
    string StandardOutput,
    string StandardError);

public sealed record SolutionCompareFile(
    string Name,
    string RelativePath,
    string Kind,
    long SizeBytes,
    DateTimeOffset LastModified);

public sealed record SolutionFileComparison(
    SolutionCompareFile LeftFile,
    SolutionCompareFile RightFile,
    int AddedCount,
    int RemovedCount,
    int ChangedCount,
    IReadOnlyList<SolutionDiffRow> Rows,
    XmlStructuredComparison? StructuredXmlComparison)
{
    public bool HasDifferences => AddedCount > 0 || RemovedCount > 0 || ChangedCount > 0;
}

public sealed record SolutionDiffRow(
    int? LeftLineNumber,
    string LeftText,
    SolutionDiffCellKind LeftKind,
    int? RightLineNumber,
    string RightText,
    SolutionDiffCellKind RightKind);

public sealed record SolutionMetadataItem(string Label, string Value);

public sealed record XmlPreviewTable(
    string Title,
    IReadOnlyList<string> Columns,
    IReadOnlyList<XmlPreviewRow> Rows);

public sealed record XmlPreviewRow(IReadOnlyList<string> Cells);

public sealed record XmlStructuredComparison(
    IReadOnlyList<XmlStructuredSummaryDifference> SummaryDifferences,
    IReadOnlyList<XmlStructuredTableDifference> TableDifferences)
{
    public bool HasDifferences => SummaryDifferences.Count > 0 || TableDifferences.Count > 0;
}

public sealed record XmlStructuredSummaryDifference(
    string Label,
    string LeftValue,
    SolutionDiffCellKind LeftKind,
    string RightValue,
    SolutionDiffCellKind RightKind);

public sealed record XmlStructuredTableDifference(
    string Title,
    IReadOnlyList<string> LeftColumns,
    IReadOnlyList<string> RightColumns,
    bool ColumnsChanged,
    IReadOnlyList<XmlStructuredTableDifferenceRow> Rows)
{
    public bool HasDifferences => ColumnsChanged || Rows.Count > 0;
}

public sealed record XmlStructuredTableDifferenceRow(
    IReadOnlyList<SolutionMetadataItem> LeftValues,
    SolutionDiffCellKind LeftKind,
    IReadOnlyList<SolutionMetadataItem> RightValues,
    SolutionDiffCellKind RightKind);

public enum SolutionDiffCellKind
{
    Empty,
    Unchanged,
    Added,
    Removed
}

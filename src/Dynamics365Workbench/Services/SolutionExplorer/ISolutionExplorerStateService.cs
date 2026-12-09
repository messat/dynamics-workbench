using Dynamics365Workbench.Models;
using MudBlazor;

namespace Dynamics365Workbench.Services.SolutionExplorer;

public interface ISolutionExplorerStateService
{
    SolutionDirectoryView? Directory { get; }
    SolutionFilePreview? SelectedFile { get; }
    string? Error { get; }
    bool IsPacking { get; }
    SolutionPackResult? PackResult { get; }
    IReadOnlyList<AlmLogLineEvent> PackLogLines { get; }
    bool PackLogPanelExpanded { get; set; }
    IReadOnlyList<SolutionCompareFile> CompareCandidates { get; }
    string? SelectedCompareFilePath { get; set; }
    SolutionFileComparison? Comparison { get; }
    string? ComparisonError { get; }
    bool IsComparisonExpanded { get; set; }

    void LoadExplorerState(string? folder, string? file, bool useWorkbenchSource);
    Task RefreshCurrentViewAsync();
    Task RunPackSolutionAsync(string solutionRelativePath, IProgress<AlmLogLineEvent>? logProgress);
    void RunComparison();
    Task DeleteUnpackedFolderAsync(SolutionExplorerItem item);
    void OpenFolder(string? relativePath, Action<string> navigate);
    void OpenItem(SolutionExplorerItem item, Action<string> navigate, bool useWorkbenchSource);
    void ToggleComparisonExpanded();

    int GetFolderCount();
    int GetFileCount();
    int GetXmlFileCount();
    IReadOnlyList<SolutionExplorerItem> GetCurrentFolderXmlFiles();
    IReadOnlyList<SolutionExplorerItem> GetTopLevelSolutionFolders();
    string GetCurrentFolderLabel(string rootFolderName);
    bool IsExplorerRoot();
    bool ShowPackPanel(bool useWorkbenchSource);
    string GetItemIcon(SolutionExplorerItem item);
    Severity GetPackAlertSeverity();
}

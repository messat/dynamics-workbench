using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.SolutionExplorer;

public interface ISolutionExplorerCoreService
{
    SolutionDirectoryView GetDirectory(string? relativePath, bool useWorkbenchRoot = false);
    SolutionFilePreview GetFilePreview(string relativeFilePath, bool useWorkbenchRoot = false);
    IReadOnlyList<SolutionCompareFile> GetCompareCandidates(string relativeFilePath, bool useWorkbenchRoot = false);
    SolutionFileComparison CompareFiles(string leftRelativePath, string rightRelativePath, bool useWorkbenchRoot = false);
    string? TryGetSolutionsRelativePath(string? candidatePath);
    string DeleteUnpackedTopLevelFolder(string relativePath);
}

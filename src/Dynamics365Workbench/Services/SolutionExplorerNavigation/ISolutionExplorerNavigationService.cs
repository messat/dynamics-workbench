namespace Dynamics365Workbench.Services.SolutionExplorerNavigation;

/// <summary>
/// Handles navigation URL and path building for solution explorer.
/// </summary>
public interface ISolutionExplorerNavigationService
{
    /// <summary>
    /// Builds a complete href for navigating to the solution explorer with optional folder parameter.
    /// </summary>
    string BuildSolutionExplorerHref(string? solutionFolder);

    /// <summary>
    /// Gets the relative path to the latest solution folder from the execution result.
    /// Returns null if the path cannot be determined.
    /// </summary>
    string? GetLatestSolutionFolderRelativePath(string? solutionFolder = null);
}

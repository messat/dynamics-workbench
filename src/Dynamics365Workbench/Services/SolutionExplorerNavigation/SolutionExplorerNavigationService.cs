using Dynamics365Workbench.Services.SolutionExplorer;

namespace Dynamics365Workbench.Services.SolutionExplorerNavigation;

public class SolutionExplorerNavigationService : ISolutionExplorerNavigationService
{
    private readonly ISolutionExplorerCoreService _explorerService;

    public SolutionExplorerNavigationService(ISolutionExplorerCoreService explorerService)
    {
        _explorerService = explorerService;
    }

    public string BuildSolutionExplorerHref(string? solutionFolder)
    {
        var relativeFolder = GetLatestSolutionFolderRelativePath(solutionFolder);
        if (string.IsNullOrWhiteSpace(relativeFolder))
        {
            return "/solution-explorer";
        }

        return $"/solution-explorer?folder={Uri.EscapeDataString(relativeFolder)}";
    }

    public string? GetLatestSolutionFolderRelativePath(string? solutionFolder = null)
    {
        try
        {
            return _explorerService.TryGetSolutionsRelativePath(solutionFolder);
        }
        catch
        {
            return null;
        }
    }
}

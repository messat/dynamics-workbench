using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.SolutionPack;

public interface ISolutionPackService
{
    Task<SolutionPackResult> PackSolutionAsync(
        string solutionRelativePath,
        string packageType,
        IProgress<AlmLogLineEvent>? logProgress = null,
        CancellationToken cancellationToken = default);
}

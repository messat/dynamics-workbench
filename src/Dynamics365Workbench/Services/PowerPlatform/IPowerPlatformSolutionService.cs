using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.PowerPlatform;

public interface IPowerPlatformSolutionService
{
    IReadOnlyList<string> GetMissingConfigurationKeys(string? environmentUrlOverride = null);
    Task<string?> GetEnvironmentDisplayNameAsync(string? environmentUrlOverride = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PowerPlatformSolutionSummary>> GetSolutionsAsync(string? environmentUrlOverride = null, CancellationToken cancellationToken = default);
    Task<PowerPlatformSolutionExport> ExportUnmanagedSolutionAsync(string solutionName, string? solutionVersion = null, string? environmentUrlOverride = null, CancellationToken cancellationToken = default);
    Task<Guid> ImportSolutionAsync(byte[] solutionContent, string? environmentUrlOverride = null, CancellationToken cancellationToken = default);
    Task<ImportJobStatusResponse?> GetImportJobStatusAsync(Guid importJobId, string? environmentUrlOverride = null, CancellationToken cancellationToken = default);
}

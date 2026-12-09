using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.Audit;

public interface IAuditService
{
    Task LogSolutionImportAsync(SolutionImportAudit audit, CancellationToken cancellationToken = default);
    Task UpdateSolutionImportAsync(int auditId, string importStatus, string? errorMessage = null, CancellationToken cancellationToken = default);
}

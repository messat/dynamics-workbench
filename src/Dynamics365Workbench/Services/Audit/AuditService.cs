using Dynamics365Workbench.Data;
using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.Audit;

public class AuditService : IAuditService
{
    private readonly AuditDbContext _dbContext;
    private readonly ILogger<AuditService> _logger;

    public AuditService(AuditDbContext dbContext, ILogger<AuditService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task LogSolutionImportAsync(SolutionImportAudit audit, CancellationToken cancellationToken = default)
    {
        try
        {
            _dbContext.SolutionImportAudits.Add(audit);
            await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogInformation(
                "Audit logged: User {UserId} imported {SolutionName} to {EnvironmentName}",
                audit.UserId,
                audit.SolutionName,
                audit.EnvironmentName);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to log audit for solution import: {SolutionName}",
                audit.SolutionName);
            throw;
        }
    }

    public async Task UpdateSolutionImportAsync(
        int auditId,
        string importStatus,
        string? errorMessage = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var audit = await _dbContext.SolutionImportAudits
                .FindAsync(new object[] { auditId }, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            if (audit == null)
            {
                _logger.LogWarning("Audit record with ID {AuditId} not found", auditId);
                return;
            }

            audit.ImportStatus = importStatus;
            audit.ErrorMessage = errorMessage;

            await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogInformation(
                "Audit updated: Solution import {AuditId} status changed to {ImportStatus}",
                auditId,
                importStatus);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update audit for solution import: {AuditId}", auditId);
            throw;
        }
    }
}

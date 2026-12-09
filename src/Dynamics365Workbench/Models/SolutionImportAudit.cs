namespace Dynamics365Workbench.Models;

public class SolutionImportAudit
{
    public int Id { get; set; }
    public Guid? ImportJobId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string EnvironmentName { get; set; } = string.Empty;
    public string EnvironmentUrl { get; set; } = string.Empty;
    public string SolutionName { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string ImportStatus { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
}

using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.TenantSolutions;

public interface ITenantSolutionsStateService
{
    List<PowerPlatformSolutionSummary> Solutions { get; set; }
    bool IsLoading { get; set; }
    string EnvironmentUrlInput { get; set; }
    string SearchText { get; set; }
    string? ErrorMessage { get; set; }
    DateTimeOffset? LastLoadedAt { get; set; }
    string? EnvironmentDisplayName { get; set; }

    IReadOnlyList<string> GetMissingConfigurationKeys();
    bool CanConnect();
    string GetDisplayEnvironmentUrl();
    string GetDisplayTenantId(string tenantId);
    string GetDisplayClientId(string clientId);
    string GetConnectionStatus();
    string GetLastLoadedText();
    int GetManagedSolutionCount();
    IReadOnlyList<PowerPlatformSolutionSummary> GetVisibleSolutions();
    bool MatchesSearch(PowerPlatformSolutionSummary solution);
    string BuildExportHref(PowerPlatformSolutionSummary solution, string baseUri);
    string FormatTimestamp(DateTimeOffset? value);
}

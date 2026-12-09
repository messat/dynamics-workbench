using Dynamics365Workbench.Models;
using Dynamics365Workbench.Services.PowerPlatform;

namespace Dynamics365Workbench.Services.TenantSolutions;

public sealed class TenantSolutionsStateService : ITenantSolutionsStateService
{
    private readonly IPowerPlatformSolutionService _solutionService;

    public List<PowerPlatformSolutionSummary> Solutions { get; set; } = [];
    public bool IsLoading { get; set; }
    public string EnvironmentUrlInput { get; set; } = string.Empty;
    public string SearchText { get; set; } = string.Empty;
    public string? ErrorMessage { get; set; }
    public DateTimeOffset? LastLoadedAt { get; set; }
    public string? EnvironmentDisplayName { get; set; }

    public TenantSolutionsStateService(IPowerPlatformSolutionService solutionService)
    {
        _solutionService = solutionService;
    }

    public IReadOnlyList<string> GetMissingConfigurationKeys() =>
        _solutionService.GetMissingConfigurationKeys(EnvironmentUrlInput);

    public bool CanConnect() => GetMissingConfigurationKeys().Count == 0;

    public string GetDisplayEnvironmentUrl() =>
        string.IsNullOrWhiteSpace(EnvironmentUrlInput) ? "Not set" : EnvironmentUrlInput;

    public string GetDisplayTenantId(string tenantId) => FormatIdentifier(tenantId);

    public string GetDisplayClientId(string clientId) => FormatIdentifier(clientId);

    public string GetConnectionStatus() => CanConnect() ? "Ready to connect" : "Configuration required";

    public string GetLastLoadedText() => LastLoadedAt?.ToLocalTime().ToString("g") ?? "Not loaded yet";

    public int GetManagedSolutionCount() => Solutions.Count(solution => solution.IsManaged);

    public IReadOnlyList<PowerPlatformSolutionSummary> GetVisibleSolutions() =>
        Solutions.Where(MatchesSearch).ToArray();

    public bool MatchesSearch(PowerPlatformSolutionSummary solution)
    {
        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        return solution.DisplayName.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
               solution.UniqueName.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
               solution.Version.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    public string BuildExportHref(PowerPlatformSolutionSummary solution, string baseUri)
    {
        var queryParts = new List<string>
        {
            $"solutionName={Uri.EscapeDataString(solution.UniqueName)}"
        };

        if (!string.IsNullOrWhiteSpace(solution.Version))
        {
            queryParts.Add($"solutionVersion={Uri.EscapeDataString(solution.Version)}");
        }

        if (!string.IsNullOrWhiteSpace(EnvironmentUrlInput))
        {
            queryParts.Add($"environmentUrl={Uri.EscapeDataString(EnvironmentUrlInput)}");
        }

        return $"{baseUri.TrimEnd('/')}/api/power-platform/solutions/export?{string.Join("&", queryParts)}";
    }

    public string FormatTimestamp(DateTimeOffset? value) =>
        value?.ToLocalTime().ToString("g") ?? "—";

    private static string FormatIdentifier(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "Not set";
        }

        return value.Length <= 16 ? value : $"{value[..8]}...{value[^4..]}";
    }
}

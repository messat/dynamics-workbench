namespace Dynamics365Workbench.Models;

public sealed class PowerPlatformSolutionSummary
{
    public string FriendlyName { get; init; } = string.Empty;

    public string UniqueName { get; init; } = string.Empty;

    public string Version { get; init; } = string.Empty;

    public bool IsManaged { get; init; }

    public DateTimeOffset? InstalledOn { get; init; }

    public DateTimeOffset? ModifiedOn { get; init; }

    public string? Description { get; init; }

    public string DisplayName =>
        string.IsNullOrWhiteSpace(FriendlyName)
            ? UniqueName
            : FriendlyName;
}

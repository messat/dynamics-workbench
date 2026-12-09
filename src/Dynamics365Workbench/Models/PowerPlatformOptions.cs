namespace Dynamics365Workbench.Models;

public sealed class PowerPlatformOptions
{
    public const string SectionName = "PowerPlatform";

    public string EnvironmentUrl { get; set; } = string.Empty;

    public List<PowerPlatformEnvironmentOptions> Environments { get; set; } = [];

    public string TenantId { get; set; } = string.Empty;

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public string ApiVersion { get; set; } = "v9.2";
}

public sealed class PowerPlatformEnvironmentOptions
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;
}

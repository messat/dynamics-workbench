using Microsoft.Extensions.Options;
using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.ConfigurationValidation;

/// <summary>
/// Checks that the ALM repo path and its unpack script exist before the export workflow runs.
/// </summary>
public sealed class ConfigurationValidationService : IConfigurationValidationService
{
    private readonly IOptions<AlmAutomationOptions> _options;

    public ConfigurationValidationService(IOptions<AlmAutomationOptions> options)
    {
        _options = options;
    }

    /// <summary>Validate export workflow configuration (returns error or null).</summary>
    public string? ValidateExportConfiguration()
    {
        var currentOptions = _options.Value;

        if (string.IsNullOrWhiteSpace(currentOptions.RepositoryRoot))
        {
            return "Set AlmAutomation:RepositoryRoot (for example with dotnet user-secrets) to connect the local ALM repo.";
        }

        if (!Directory.Exists(currentOptions.RepositoryRoot))
        {
            return $"Configured ALM repo path was not found: {currentOptions.RepositoryRoot}";
        }

        var resolvedScriptPath = ResolveScriptPath(currentOptions);
        if (!File.Exists(resolvedScriptPath))
        {
            return $"Unpack script was not found: {resolvedScriptPath}";
        }

        return null; // Valid
    }

    /// <summary>Resolve the configured unpack script path relative to the repository root.</summary>
    private static string ResolveScriptPath(AlmAutomationOptions options) =>
        Path.IsPathRooted(options.UnpackScriptPath)
            ? options.UnpackScriptPath
            : Path.GetFullPath(Path.Combine(options.RepositoryRoot, options.UnpackScriptPath));
}

namespace Dynamics365Workbench.Services.ConfigurationValidation;

/// <summary>
/// Validates configuration requirements for the export workflow.
/// </summary>
public interface IConfigurationValidationService
{
    /// <summary>Validate export solution configuration (returns error message or null).</summary>
    string? ValidateExportConfiguration();
}

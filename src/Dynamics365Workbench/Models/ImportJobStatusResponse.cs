using System.Text.Json.Serialization;

namespace Dynamics365Workbench.Models;

public sealed class ImportJobStatusResponse
{
    [JsonPropertyName("progress")]
    public decimal Progress { get; set; }

    [JsonPropertyName("solutionname")]
    public string? SolutionName { get; set; }
}

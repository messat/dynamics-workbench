namespace Dynamics365Workbench.Models;

public sealed class PowerPlatformSolutionExport
{
    public string FileName { get; init; } = string.Empty;

    public byte[] Content { get; init; } = [];
}

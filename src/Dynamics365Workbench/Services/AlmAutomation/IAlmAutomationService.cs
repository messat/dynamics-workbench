using Microsoft.AspNetCore.Components.Forms;
using Dynamics365Workbench.Models;

namespace Dynamics365Workbench.Services.AlmAutomation;

public interface IAlmAutomationService
{
    Task<AlmExecutionResult> ProcessSolutionAsync(
        IBrowserFile file,
        string? commitMessage,
        IProgress<AlmLogLineEvent>? logProgress = null,
        CancellationToken cancellationToken = default);
}

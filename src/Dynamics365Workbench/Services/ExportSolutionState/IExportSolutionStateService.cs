using Dynamics365Workbench.Models;
using Microsoft.AspNetCore.Components.Forms;

namespace Dynamics365Workbench.Services.ExportSolutionState;

/// <summary>
/// Manages export solution workflow state (file, upload status, results, log lines).
/// </summary>
public interface IExportSolutionStateService
{
    IBrowserFile? SelectedFile { get; }
    bool IsUploading { get; }
    AlmExecutionResult? Result { get; }
    IReadOnlyList<AlmLogLineEvent> LiveLogLines { get; }
    string? RejectedUploadName { get; }
    string? CommitMessage { get; set; }
    bool HasSelectedFile { get; }
    bool IsUploadButtonDisabled { get; }
    bool ShouldShowResult { get; }

    void SetSelectedFile(IBrowserFile? file, bool isValidZip);
    void StartUpload();
    void AddLogLine(AlmLogLineEvent logLine);
    void CompleteUpload(AlmExecutionResult result);
    void FailUpload(string errorMessage, IBrowserFile selectedFile, string repositoryRoot);
    void DismissUploadTypeWarning();
}

using Dynamics365Workbench.Models;
using Microsoft.AspNetCore.Components.Forms;

namespace Dynamics365Workbench.Services.ExportSolutionState;

/// <summary>
/// Encapsulates export solution workflow state (file, upload status, results, logs).
/// </summary>
public sealed class ExportSolutionStateService : IExportSolutionStateService
{
    private IBrowserFile? _selectedFile;
    private bool _isUploading;
    private AlmExecutionResult? _result;
    private readonly List<AlmLogLineEvent> _liveLogLines = [];
    private string? _rejectedUploadName;

    public IBrowserFile? SelectedFile => _selectedFile;
    public string? CommitMessage { get; set; }
    public bool IsUploading => _isUploading;
    public AlmExecutionResult? Result => _result;
    public IReadOnlyList<AlmLogLineEvent> LiveLogLines => _liveLogLines.AsReadOnly();
    public string? RejectedUploadName => _rejectedUploadName;

    /// <summary>Set the selected file, or remember its name for the warning when it is not a .zip.</summary>
    public void SetSelectedFile(IBrowserFile? file, bool isValidZip)
    {
        _result = null;
        _liveLogLines.Clear();
        _selectedFile = null;
        _rejectedUploadName = null;

        if (file is null)
        {
            return;
        }

        if (!isValidZip)
        {
            _rejectedUploadName = file.Name;
            return;
        }

        _selectedFile = file;
    }

    /// <summary>Mark upload as starting and clear previous state.</summary>
    public void StartUpload()
    {
        _isUploading = true;
        _result = null;
        _liveLogLines.Clear();
    }

    /// <summary>Add a log line from the upload stream.</summary>
    public void AddLogLine(AlmLogLineEvent logLine)
    {
        _liveLogLines.Add(logLine);
    }

    /// <summary>Mark upload complete with result.</summary>
    public void CompleteUpload(AlmExecutionResult result)
    {
        _result = result;
        _isUploading = false;
    }

    /// <summary>Mark upload failed with error message.</summary>
    public void FailUpload(string errorMessage, IBrowserFile selectedFile, string repositoryRoot)
    {
        _liveLogLines.Add(new AlmLogLineEvent(errorMessage, FromErrorStream: true));
        _result = new AlmExecutionResult(
            false,
            -1,
            selectedFile.Name,
            repositoryRoot,
            null,
            null,
            string.Empty,
            errorMessage);
        _isUploading = false;
    }

    /// <summary>Clear the rejected file warning.</summary>
    public void DismissUploadTypeWarning()
    {
        _rejectedUploadName = null;
    }

    public bool HasSelectedFile => _selectedFile is not null;
    public bool IsUploadButtonDisabled => _isUploading || !HasSelectedFile;
    public bool ShouldShowResult => _result is not null || _isUploading;
}

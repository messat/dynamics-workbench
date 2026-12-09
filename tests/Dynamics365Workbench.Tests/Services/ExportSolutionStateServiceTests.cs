using Dynamics365Workbench.Models;
using Dynamics365Workbench.Services.ExportSolutionState;
using Dynamics365Workbench.Tests.TestSupport;

namespace Dynamics365Workbench.Tests.Services;

public class ExportSolutionStateServiceTests
{
    private ExportSolutionStateService _state = null!;

    [SetUp]
    public void SetUp() => _state = new ExportSolutionStateService();

    [Test]
    public void StartsEmpty_WithTheUploadButtonDisabled()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_state.HasSelectedFile, Is.False);
            Assert.That(_state.IsUploading, Is.False);
            Assert.That(_state.IsUploadButtonDisabled, Is.True);
            Assert.That(_state.ShouldShowResult, Is.False);
            Assert.That(_state.LiveLogLines, Is.Empty);
        });
    }

    [Test]
    public void SetSelectedFile_WithAZip_EnablesTheUploadButton()
    {
        _state.SetSelectedFile(TestFactory.BrowserFile("MySolution.zip"), isValidZip: true);

        Assert.Multiple(() =>
        {
            Assert.That(_state.HasSelectedFile, Is.True);
            Assert.That(_state.IsUploadButtonDisabled, Is.False);
            Assert.That(_state.RejectedUploadName, Is.Null);
        });
    }

    [Test]
    public void SetSelectedFile_WithANonZip_RejectsItAndRemembersTheName()
    {
        _state.SetSelectedFile(TestFactory.BrowserFile("notes.txt"), isValidZip: false);

        Assert.Multiple(() =>
        {
            Assert.That(_state.HasSelectedFile, Is.False);
            Assert.That(_state.RejectedUploadName, Is.EqualTo("notes.txt"));
        });

        _state.DismissUploadTypeWarning();
        Assert.That(_state.RejectedUploadName, Is.Null);
    }

    [Test]
    public void SetSelectedFile_ClearsThePreviousRunsResultAndLog()
    {
        _state.SetSelectedFile(TestFactory.BrowserFile("First.zip"), isValidZip: true);
        _state.StartUpload();
        _state.AddLogLine(new AlmLogLineEvent("line", false));
        _state.CompleteUpload(SuccessResult());

        _state.SetSelectedFile(TestFactory.BrowserFile("Second.zip"), isValidZip: true);

        Assert.Multiple(() =>
        {
            Assert.That(_state.Result, Is.Null);
            Assert.That(_state.LiveLogLines, Is.Empty);
        });
    }

    [Test]
    public void AnUpload_GoesFromStartToComplete()
    {
        _state.SetSelectedFile(TestFactory.BrowserFile("MySolution.zip"), isValidZip: true);

        _state.StartUpload();
        Assert.Multiple(() =>
        {
            Assert.That(_state.IsUploading, Is.True);
            Assert.That(_state.IsUploadButtonDisabled, Is.True, "The button is disabled while uploading.");
            Assert.That(_state.ShouldShowResult, Is.True, "The result panel shows while the script runs.");
        });

        _state.AddLogLine(new AlmLogLineEvent("Unpacking solution...", false));
        _state.AddLogLine(new AlmLogLineEvent("Branch used: feature/mysolution", false));
        var result = SuccessResult();
        _state.CompleteUpload(result);

        Assert.Multiple(() =>
        {
            Assert.That(_state.IsUploading, Is.False);
            Assert.That(_state.Result, Is.SameAs(result));
            Assert.That(_state.LiveLogLines.Select(l => l.Line), Is.EqualTo(new[] { "Unpacking solution...", "Branch used: feature/mysolution" }));
        });
    }

    [Test]
    public void FailUpload_RecordsAFailedResultAndAnErrorLogLine()
    {
        var file = TestFactory.BrowserFile("MySolution.zip");
        _state.SetSelectedFile(file, isValidZip: true);
        _state.StartUpload();

        _state.FailUpload("Unpack script was not found", file, @"C:\repo");

        Assert.Multiple(() =>
        {
            Assert.That(_state.IsUploading, Is.False);
            Assert.That(_state.Result!.Success, Is.False);
            Assert.That(_state.Result.ExitCode, Is.EqualTo(-1));
            Assert.That(_state.Result.StandardError, Is.EqualTo("Unpack script was not found"));
            Assert.That(_state.LiveLogLines.Single().FromErrorStream, Is.True);
        });
    }

    private static AlmExecutionResult SuccessResult() =>
        new(true, 0, @"C:\uploads\MySolution.zip", @"C:\repo", "feature/mysolution", @"C:\repo\solutions\MySolution", "out", string.Empty);
}

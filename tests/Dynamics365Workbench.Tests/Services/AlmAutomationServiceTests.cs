using Dynamics365Workbench.Models;
using Dynamics365Workbench.Services.AlmAutomation;
using Dynamics365Workbench.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dynamics365Workbench.Tests.Services;

/// <summary>
/// Runs the app's real Invoke-AlmUnpack.ps1 wrapper against a stub Unpack-And-Push.ps1, which prints the
/// same "Branch used:" and "Solution unpacked to:" lines as the real script without touching git.
/// </summary>
[Platform("Win")]
public class AlmAutomationServiceTests
{
    private const string StubUnpackScript = """
        param([string]$RepoPath, [string]$ZipPath, [string]$CommitMessage)
        Write-Host "Using solution zip: $ZipPath"
        Write-Host "Commit message: $CommitMessage"
        Write-Host "Branch used: feature/mysolution"
        Write-Host "Solution unpacked to: $RepoPath\solutions\MySolution"
        """;

    private TempDirectory _repo = null!;
    private TempDirectory _contentRoot = null!;

    [SetUp]
    public void SetUp()
    {
        _repo = new TempDirectory();
        _contentRoot = new TempDirectory();
        _repo.WriteFile("scripts/Unpack-And-Push.ps1", StubUnpackScript);

        // The wrapper ships with the app (Automation\*.ps1 is copied to the build output).
        var wrapper = Path.Combine(AppContext.BaseDirectory, "Automation", "Invoke-AlmUnpack.ps1");
        Assert.That(File.Exists(wrapper), Is.True, $"Expected the app's wrapper script at {wrapper}");
        _contentRoot.WriteFile("Automation/Invoke-AlmUnpack.ps1", File.ReadAllText(wrapper));
    }

    [TearDown]
    public void TearDown()
    {
        _repo.Dispose();
        _contentRoot.Dispose();
    }

    private AlmAutomationService CreateService(Action<AlmAutomationOptions>? configure = null) =>
        new(
            TestFactory.AlmOptions(o =>
            {
                o.RepositoryRoot = _repo.Path;
                configure?.Invoke(o);
            }),
            TestFactory.Environment(_contentRoot.Path),
            NullLogger<AlmAutomationService>.Instance);

    [Test]
    public async Task ProcessSolutionAsync_SavesTheZip_RunsTheScript_AndReadsTheResult()
    {
        var progress = new CollectingProgress<AlmLogLineEvent>();
        var file = TestFactory.BrowserFile("MySolution_1_0_0_0.zip");

        var result = await CreateService().ProcessSolutionAsync(file, "  Add MySolution  ", progress);

        var savedZip = _contentRoot.Combine("App_Data/Uploads/MySolution_1_0_0_0.zip");
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, result.StandardError);
            Assert.That(result.ExitCode, Is.EqualTo(0));
            Assert.That(result.ZipPath, Is.EqualTo(savedZip));
            Assert.That(File.Exists(savedZip), Is.True, "The upload is saved under App_Data\\Uploads.");
            Assert.That(result.BranchName, Is.EqualTo("feature/mysolution"));
            Assert.That(result.SolutionFolder, Is.EqualTo($@"{_repo.Path}\solutions\MySolution"));
            Assert.That(result.StandardOutput, Does.Contain("Commit message: Add MySolution"), "The commit message is trimmed.");
            Assert.That(progress.Items.Select(i => i.Line), Does.Contain("Branch used: feature/mysolution"), "Output is streamed line by line.");
        });
    }

    [Test]
    public async Task ProcessSolutionAsync_MakesUpACommitMessage_WhenNoneIsGiven()
    {
        var result = await CreateService().ProcessSolutionAsync(TestFactory.BrowserFile("MySolution_1_0_0_0.zip"), "  ");

        Assert.That(result.StandardOutput,
            Does.Contain("Commit message: Updated unpacked Power Platform solution for MySolution_1_0_0_0"));
    }

    [Test]
    public async Task ProcessSolutionAsync_ReportsAFailingScript()
    {
        _repo.WriteFile("scripts/Unpack-And-Push.ps1", "Write-Error 'git push failed.'; exit 1");

        var result = await CreateService().ProcessSolutionAsync(TestFactory.BrowserFile("MySolution.zip"), "Add MySolution");

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ExitCode, Is.Not.EqualTo(0));
            Assert.That(result.BranchName, Is.Null);
        });
    }

    [Test]
    public void ProcessSolutionAsync_RejectsFilesThatAreNotZips()
    {
        var exception = Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService().ProcessSolutionAsync(TestFactory.BrowserFile("notes.txt"), "Add notes"));

        Assert.That(exception!.Message, Is.EqualTo("Only .zip files can be processed by the workbench."));
    }

    [Test]
    public void ProcessSolutionAsync_RejectsUploadsOverTheSizeLimit()
    {
        var twoMegabytes = new byte[2 * 1024 * 1024];
        var service = CreateService(o => o.MaxUploadSizeMb = 1);

        var exception = Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ProcessSolutionAsync(TestFactory.BrowserFile("Big.zip", twoMegabytes), "Add Big"));

        Assert.That(exception!.Message, Is.EqualTo("The uploaded file exceeds the configured 1 MB limit."));
    }

    [Test]
    public void ProcessSolutionAsync_ExplainsAMissingRepositoryRoot()
    {
        var exception = Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService(o => o.RepositoryRoot = string.Empty).ProcessSolutionAsync(TestFactory.BrowserFile("MySolution.zip"), "x"));

        Assert.That(exception!.Message, Is.EqualTo("Set AlmAutomation:RepositoryRoot before uploading a solution."));
    }

    [Test]
    public void ProcessSolutionAsync_ExplainsAMissingUnpackScript()
    {
        File.Delete(_repo.Combine("scripts/Unpack-And-Push.ps1"));

        Assert.ThrowsAsync<FileNotFoundException>(() =>
            CreateService().ProcessSolutionAsync(TestFactory.BrowserFile("MySolution.zip"), "x"));
    }
}

using Dynamics365Workbench.Models;
using Dynamics365Workbench.Services.SolutionPack;
using Dynamics365Workbench.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dynamics365Workbench.Tests.Services;

/// <summary>
/// Runs a stub Pack-Solution.ps1 through powershell.exe. The stub answers the same two prompts as the real
/// script (folder number, package type) and echoes them back, so the test can check what the app sent.
/// </summary>
[Platform("Win")]
public class SolutionPackServiceTests
{
    private const string StubPackScript = """
        param([string]$RepoPath)
        $choice = Read-Host "Enter the number of the solution folder to pack"
        $packageType = Read-Host "Enter package type (Managed/Unmanaged)"
        Write-Host "Repo path: $RepoPath"
        Write-Host "Packing solution..."
        Write-Host "Packed solution created at: C:\packed\$choice-$packageType.zip"
        """;

    private TempDirectory _repo = null!;
    private TempDirectory _contentRoot = null!;

    [SetUp]
    public void SetUp()
    {
        _repo = new TempDirectory();
        _contentRoot = new TempDirectory();
        _repo.CreateFolder("solutions/Alpha");
        _repo.CreateFolder("solutions/Beta");
        _repo.CreateFolder("solutions/Gamma");
        _repo.WriteFile("scripts/Pack-Solution.ps1", StubPackScript);
    }

    [TearDown]
    public void TearDown()
    {
        _repo.Dispose();
        _contentRoot.Dispose();
    }

    private SolutionPackService CreateService(Action<AlmAutomationOptions>? configure = null) =>
        new(
            TestFactory.AlmOptions(o =>
            {
                o.RepositoryRoot = _repo.Path;
                configure?.Invoke(o);
            }),
            TestFactory.Environment(_contentRoot.Path),
            NullLogger<SolutionPackService>.Instance);

    [Test]
    public async Task PackSolutionAsync_AnswersThePromptsWithTheFolderNumberAndPackageType()
    {
        var progress = new CollectingProgress<AlmLogLineEvent>();

        var result = await CreateService().PackSolutionAsync("beta", "Managed", progress);

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True, result.StandardError);
            Assert.That(result.SolutionName, Is.EqualTo("Beta"));
            Assert.That(result.PackageType, Is.EqualTo("Managed"));
            Assert.That(result.OutputZipPath, Is.EqualTo(@"C:\packed\2-Managed.zip"), "Beta is folder 2 of 3 in alphabetical order.");
            Assert.That(progress.Items.Select(i => i.Line), Does.Contain("Packing solution..."));
        });
    }

    [TestCase("")]
    [TestCase("Unmanaged")]
    public async Task PackSolutionAsync_DefaultsToUnmanaged(string packageType)
    {
        var result = await CreateService().PackSolutionAsync("Alpha", packageType);

        Assert.That(result.OutputZipPath, Is.EqualTo(@"C:\packed\1-Unmanaged.zip"));
    }

    [Test]
    public async Task PackSolutionAsync_ReportsAFailingScript()
    {
        _repo.WriteFile("scripts/Pack-Solution.ps1", "Write-Error 'SolutionPackager failed'; exit 3");

        var result = await CreateService().PackSolutionAsync("Alpha", "Unmanaged");

        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.ExitCode, Is.EqualTo(3));
            Assert.That(result.OutputZipPath, Is.Null);
        });
    }

    [TestCase("Alpha/Other")]
    [TestCase("")]
    public void PackSolutionAsync_OnlyPacksTopLevelSolutionFolders(string folder)
    {
        var exception = Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().PackSolutionAsync(folder, "Unmanaged"));

        Assert.That(exception!.Message, Is.EqualTo("Choose a top-level solution folder before packing."));
    }

    [Test]
    public void PackSolutionAsync_RejectsAnUnknownPackageType()
    {
        Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().PackSolutionAsync("Alpha", "Both"));
    }

    [Test]
    public void PackSolutionAsync_RejectsAnUnknownSolutionFolder()
    {
        Assert.ThrowsAsync<DirectoryNotFoundException>(() => CreateService().PackSolutionAsync("Delta", "Unmanaged"));
    }

    [Test]
    public void PackSolutionAsync_ExplainsAMissingPackScript()
    {
        File.Delete(_repo.Combine("scripts/Pack-Solution.ps1"));

        Assert.ThrowsAsync<FileNotFoundException>(() => CreateService().PackSolutionAsync("Alpha", "Unmanaged"));
    }

    [Test]
    public void PackSolutionAsync_ExplainsAMissingRepositoryRoot()
    {
        var exception = Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService(o => o.RepositoryRoot = string.Empty).PackSolutionAsync("Alpha", "Unmanaged"));

        Assert.That(exception!.Message, Is.EqualTo("Set AlmAutomation:RepositoryRoot before packing a solution."));
    }
}

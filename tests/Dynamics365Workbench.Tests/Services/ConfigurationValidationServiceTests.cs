using Dynamics365Workbench.Services.ConfigurationValidation;
using Dynamics365Workbench.Tests.TestSupport;

namespace Dynamics365Workbench.Tests.Services;

public class ConfigurationValidationServiceTests
{
    private TempDirectory _repo = null!;

    [SetUp]
    public void SetUp() => _repo = new TempDirectory();

    [TearDown]
    public void TearDown() => _repo.Dispose();

    [TestCase("")]
    [TestCase("   ")]
    public void ReportsAMissingRepositoryRoot(string repositoryRoot)
    {
        var service = new ConfigurationValidationService(TestFactory.AlmOptions(o => o.RepositoryRoot = repositoryRoot));

        Assert.That(service.ValidateExportConfiguration(), Does.StartWith("Set AlmAutomation:RepositoryRoot"));
    }

    [Test]
    public void ReportsARepositoryRootThatDoesNotExist()
    {
        var missingPath = _repo.Combine("does-not-exist");
        var service = new ConfigurationValidationService(TestFactory.AlmOptions(o => o.RepositoryRoot = missingPath));

        Assert.That(service.ValidateExportConfiguration(), Is.EqualTo($"Configured ALM repo path was not found: {missingPath}"));
    }

    [Test]
    public void ReportsAMissingUnpackScript()
    {
        var service = new ConfigurationValidationService(TestFactory.AlmOptions(o => o.RepositoryRoot = _repo.Path));

        Assert.That(service.ValidateExportConfiguration(), Does.StartWith("Unpack script was not found:")
            .And.EndWith(Path.Combine("scripts", "Unpack-And-Push.ps1")));
    }

    [Test]
    public void ReturnsNull_WhenTheRepoAndDefaultScriptExist()
    {
        _repo.WriteFile("scripts/Unpack-And-Push.ps1", "# stub");
        var service = new ConfigurationValidationService(TestFactory.AlmOptions(o => o.RepositoryRoot = _repo.Path));

        Assert.That(service.ValidateExportConfiguration(), Is.Null);
    }

    [Test]
    public void AcceptsAnAbsoluteUnpackScriptPath()
    {
        using var elsewhere = new TempDirectory();
        var scriptPath = elsewhere.WriteFile("custom/Unpack.ps1", "# stub");
        var service = new ConfigurationValidationService(TestFactory.AlmOptions(o =>
        {
            o.RepositoryRoot = _repo.Path;
            o.UnpackScriptPath = scriptPath;
        }));

        Assert.That(service.ValidateExportConfiguration(), Is.Null);
    }
}

using Dynamics365Workbench.Models;
using Dynamics365Workbench.Services.PowerPlatform;
using Dynamics365Workbench.Services.TenantSolutions;
using NSubstitute;

namespace Dynamics365Workbench.Tests.Services;

public class TenantSolutionsStateServiceTests
{
    private IPowerPlatformSolutionService _solutionService = null!;
    private TenantSolutionsStateService _state = null!;

    [SetUp]
    public void SetUp()
    {
        _solutionService = Substitute.For<IPowerPlatformSolutionService>();
        _solutionService.GetMissingConfigurationKeys(Arg.Any<string?>()).Returns([]);
        _state = new TenantSolutionsStateService(_solutionService);
    }

    [Test]
    public void CanConnect_WhenNothingIsMissing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_state.CanConnect(), Is.True);
            Assert.That(_state.GetConnectionStatus(), Is.EqualTo("Ready to connect"));
        });
    }

    [Test]
    public void CannotConnect_WhenConfigurationIsMissing()
    {
        _solutionService.GetMissingConfigurationKeys(Arg.Any<string?>()).Returns(["PowerPlatform:ClientSecret"]);

        Assert.Multiple(() =>
        {
            Assert.That(_state.CanConnect(), Is.False);
            Assert.That(_state.GetConnectionStatus(), Is.EqualTo("Configuration required"));
            Assert.That(_state.GetMissingConfigurationKeys(), Is.EqualTo(new[] { "PowerPlatform:ClientSecret" }));
        });
    }

    [Test]
    public void GetMissingConfigurationKeys_PassesTheEnvironmentUrlOverrideThrough()
    {
        _state.EnvironmentUrlInput = "https://override.crm.dynamics.com";

        _state.GetMissingConfigurationKeys();

        _solutionService.Received().GetMissingConfigurationKeys("https://override.crm.dynamics.com");
    }

    [Test]
    public void GetDisplayTenantId_MasksTheMiddleOfLongIds()
    {
        Assert.That(
            _state.GetDisplayTenantId("12345678-aaaa-bbbb-cccc-1234567890ab"),
            Is.EqualTo("12345678...90ab"));
    }

    [TestCase("", "Not set")]
    [TestCase("   ", "Not set")]
    [TestCase("short-id", "short-id")]
    [TestCase("exactly16chars!!", "exactly16chars!!")]
    public void GetDisplayClientId_HandlesEmptyAndShortValues(string clientId, string expected)
    {
        Assert.That(_state.GetDisplayClientId(clientId), Is.EqualTo(expected));
    }

    [Test]
    public void GetDisplayEnvironmentUrl_ShowsNotSetWhenEmpty()
    {
        Assert.That(_state.GetDisplayEnvironmentUrl(), Is.EqualTo("Not set"));

        _state.EnvironmentUrlInput = "https://org.crm.dynamics.com";
        Assert.That(_state.GetDisplayEnvironmentUrl(), Is.EqualTo("https://org.crm.dynamics.com"));
    }

    [TestCase("", 3)]
    [TestCase("world", 1)]
    [TestCase("MO_WORLDCUP", 1)]
    [TestCase("1.0.0.2", 1)]
    [TestCase("apple", 1)]
    [TestCase("1.0.0", 3)]
    [TestCase("nothing matches", 0)]
    public void GetVisibleSolutions_FiltersByDisplayNameUniqueNameOrVersion(string search, int expectedCount)
    {
        _state.Solutions = SampleSolutions();
        _state.SearchText = search;

        Assert.That(_state.GetVisibleSolutions(), Has.Count.EqualTo(expectedCount));
    }

    [Test]
    public void GetManagedSolutionCount_CountsOnlyManagedSolutions()
    {
        _state.Solutions = SampleSolutions();

        Assert.That(_state.GetManagedSolutionCount(), Is.EqualTo(1));
    }

    [Test]
    public void BuildExportHref_IncludesSolutionVersionAndEnvironment()
    {
        _state.EnvironmentUrlInput = "https://org.crm.dynamics.com";
        var solution = new PowerPlatformSolutionSummary { UniqueName = "mo_Solution", Version = "1.0.0.1" };

        var href = _state.BuildExportHref(solution, "https://localhost:7227/");

        Assert.That(href, Is.EqualTo(
            "https://localhost:7227/api/power-platform/solutions/export" +
            "?solutionName=mo_Solution&solutionVersion=1.0.0.1" +
            "&environmentUrl=https%3A%2F%2Forg.crm.dynamics.com"));
    }

    [Test]
    public void BuildExportHref_LeavesOutEmptyVersionAndEnvironment_AndEscapesNames()
    {
        var solution = new PowerPlatformSolutionSummary { UniqueName = "My Solution&Co" };

        var href = _state.BuildExportHref(solution, "https://localhost:7227");

        Assert.That(href, Is.EqualTo(
            "https://localhost:7227/api/power-platform/solutions/export?solutionName=My%20Solution%26Co"));
    }

    [Test]
    public void LastLoadedAndTimestamps_ShowPlaceholdersWhenMissing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_state.GetLastLoadedText(), Is.EqualTo("Not loaded yet"));
            Assert.That(_state.FormatTimestamp(null), Is.EqualTo("\u2014"));
        });
    }

    private static List<PowerPlatformSolutionSummary> SampleSolutions() =>
    [
        new() { FriendlyName = "World cup entity", UniqueName = "mo_WorldCup", Version = "1.0.0.1" },
        new() { FriendlyName = "Apple entity", UniqueName = "Appleentity", Version = "1.0.0.2" },
        new() { FriendlyName = "", UniqueName = "ManagedThing", Version = "1.0.0.0", IsManaged = true },
    ];
}

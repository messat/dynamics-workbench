using Dynamics365Workbench.Models;
using Dynamics365Workbench.Services.PowerPlatform;
using Dynamics365Workbench.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Dynamics365Workbench.Tests.Services;

/// <summary>
/// These tests only cover the configuration checks, which run before any call to Dataverse,
/// so no tenant, environment or network access is needed.
/// </summary>
public class PowerPlatformSolutionServiceTests
{
    private static PowerPlatformSolutionService CreateService(Action<PowerPlatformOptions>? configure = null) =>
        new(
            Substitute.For<IHttpClientFactory>(),
            TestFactory.PowerPlatformOptions(configure),
            NullLogger<PowerPlatformSolutionService>.Instance);

    private static void FullyConfigured(PowerPlatformOptions options)
    {
        options.EnvironmentUrl = "https://org.crm.dynamics.com";
        options.TenantId = "tenant";
        options.ClientId = "client";
        options.ClientSecret = "secret";
    }

    [Test]
    public void GetMissingConfigurationKeys_ListsEveryBlankSetting()
    {
        var service = CreateService();

        Assert.That(service.GetMissingConfigurationKeys(), Is.EqualTo(new[]
        {
            "PowerPlatform:EnvironmentUrl",
            "PowerPlatform:TenantId",
            "PowerPlatform:ClientId",
            "PowerPlatform:ClientSecret",
        }));
    }

    [Test]
    public void GetMissingConfigurationKeys_IsEmpty_WhenEverythingIsSet()
    {
        Assert.That(CreateService(FullyConfigured).GetMissingConfigurationKeys(), Is.Empty);
    }

    [Test]
    public void GetMissingConfigurationKeys_AcceptsAnEnvironmentUrlOverride()
    {
        var service = CreateService(options =>
        {
            FullyConfigured(options);
            options.EnvironmentUrl = string.Empty;
        });

        Assert.Multiple(() =>
        {
            Assert.That(service.GetMissingConfigurationKeys(), Is.EqualTo(new[] { "PowerPlatform:EnvironmentUrl" }));
            Assert.That(service.GetMissingConfigurationKeys("https://override.crm.dynamics.com"), Is.Empty);
        });
    }

    [Test]
    public void GetSolutionsAsync_FailsFast_WithoutCallingDataverse_WhenConfigurationIsMissing()
    {
        var httpClientFactory = Substitute.For<IHttpClientFactory>();
        var service = new PowerPlatformSolutionService(
            httpClientFactory,
            TestFactory.PowerPlatformOptions(options => options.EnvironmentUrl = "https://org.crm.dynamics.com"),
            NullLogger<PowerPlatformSolutionService>.Instance);

        var exception = Assert.ThrowsAsync<InvalidOperationException>(() => service.GetSolutionsAsync());

        Assert.Multiple(() =>
        {
            Assert.That(exception!.Message, Does.Contain("PowerPlatform:ClientSecret"));
            httpClientFactory.DidNotReceive().CreateClient(Arg.Any<string>());
        });
    }

    [Test]
    public void ImportSolutionAsync_FailsFast_WhenConfigurationIsMissing()
    {
        var service = CreateService();

        var exception = Assert.ThrowsAsync<InvalidOperationException>(() => service.ImportSolutionAsync([1, 2, 3]));

        Assert.That(exception!.Message, Does.EndWith("before importing Dataverse solutions."));
    }

    [Test]
    public void ImportSolutionAsync_RejectsAnEmptySolutionFile()
    {
        var service = CreateService(FullyConfigured);

        var exception = Assert.ThrowsAsync<InvalidOperationException>(() => service.ImportSolutionAsync([]));

        Assert.That(exception!.Message, Is.EqualTo("Solution content cannot be empty."));
    }
}

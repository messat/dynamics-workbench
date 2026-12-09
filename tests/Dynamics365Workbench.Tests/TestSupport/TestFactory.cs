using Dynamics365Workbench.Models;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Dynamics365Workbench.Tests.TestSupport;

/// <summary>
/// Small helpers for building the objects the services need, without a real host.
/// </summary>
public static class TestFactory
{
    public static IWebHostEnvironment Environment(string contentRootPath)
    {
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.ContentRootPath.Returns(contentRootPath);
        return environment;
    }

    public static IOptions<AlmAutomationOptions> AlmOptions(Action<AlmAutomationOptions>? configure = null)
    {
        var options = new AlmAutomationOptions();
        configure?.Invoke(options);
        return Options.Create(options);
    }

    public static IOptions<PowerPlatformOptions> PowerPlatformOptions(Action<PowerPlatformOptions>? configure = null)
    {
        var options = new PowerPlatformOptions();
        configure?.Invoke(options);
        return Options.Create(options);
    }

    public static IBrowserFile BrowserFile(string name, byte[]? content = null)
    {
        var bytes = content ?? [0x50, 0x4B, 0x03, 0x04];
        var file = Substitute.For<IBrowserFile>();
        file.Name.Returns(name);
        file.Size.Returns(bytes.LongLength);
        file.OpenReadStream(Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(_ => new MemoryStream(bytes));
        return file;
    }
}

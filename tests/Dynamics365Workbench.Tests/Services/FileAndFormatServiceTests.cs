using Dynamics365Workbench.Services.FileAndFormat;

namespace Dynamics365Workbench.Tests.Services;

[SetCulture("en-GB")]
public class FileAndFormatServiceTests
{
    private readonly FileAndFormatService _service = new();

    [TestCase("MySolution_1_0_0_0.zip")]
    [TestCase("UPPERCASE.ZIP")]
    [TestCase("Mixed.Zip")]
    public void IsZipFileName_ReturnsTrue_ForZipFiles(string fileName)
    {
        Assert.That(_service.IsZipFileName(fileName), Is.True);
    }

    [TestCase("MySolution.xml")]
    [TestCase("archive.zip.txt")]
    [TestCase("zip")]
    [TestCase("")]
    public void IsZipFileName_ReturnsFalse_ForOtherFiles(string fileName)
    {
        Assert.That(_service.IsZipFileName(fileName), Is.False);
    }

    [TestCase(0, "0.0 KB")]
    [TestCase(512, "0.5 KB")]
    [TestCase(1024, "1.0 KB")]
    [TestCase(1536, "1.5 KB")]
    [TestCase(1048575, "1024.0 KB")]
    [TestCase(1048576, "1.0 MB")]
    [TestCase(5767168, "5.5 MB")]
    public void FormatFileSize_UsesKilobytesBelowOneMegabyte_AndMegabytesAbove(long bytes, string expected)
    {
        Assert.That(_service.FormatFileSize(bytes), Is.EqualTo(expected));
    }
}

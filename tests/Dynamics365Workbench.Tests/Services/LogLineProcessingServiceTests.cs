using Dynamics365Workbench.Services.LogLineProcessing;

namespace Dynamics365Workbench.Tests.Services;

public class LogLineProcessingServiceTests
{
    private readonly LogLineProcessingService _service = new();

    [TestCase("Error: SolutionPackager.exe not found anywhere under the tools folder.")]
    [TestCase("git push failed.")]
    [TestCase("Unhandled exception while unpacking")]
    [TestCase("Access denied")]
    [TestCase("Unable to find the solution zip")]
    public void ClassifyLogLine_FlagsErrorLines(string line)
    {
        Assert.That(_service.ClassifyLogLine(line, overallSuccess: true), Is.EqualTo(LogLineKind.Error));
    }

    [TestCase("Branch used: feature/mysolution")]
    [TestCase("Solution unpacked to: C:\\repo\\solutions\\MySolution")]
    [TestCase("Switched to a new branch 'feature/mysolution'")]
    [TestCase(" * [new branch]      feature/mysolution -> feature/mysolution")]
    [TestCase("To https://dev.azure.com/org/project/_git/repo")]
    [TestCase("Import completed successfully")]
    public void ClassifyLogLine_FlagsSuccessLines_EvenWhenTheRunFailed(string line)
    {
        Assert.That(_service.ClassifyLogLine(line, overallSuccess: false), Is.EqualTo(LogLineKind.Success));
    }

    [Test]
    public void ClassifyLogLine_ErrorWordsWinOverSuccessWords()
    {
        Assert.That(
            _service.ClassifyLogLine("Push failed after the commit succeeded", overallSuccess: true),
            Is.EqualTo(LogLineKind.Error));
    }

    [TestCase("Unpacking solution...")]
    [TestCase("Writing objects: 100% (12/12), done.")]
    public void ClassifyLogLine_TreatsProgressLinesAsSuccess_OnlyWhenTheRunSucceeded(string line)
    {
        Assert.Multiple(() =>
        {
            Assert.That(_service.ClassifyLogLine(line, overallSuccess: true), Is.EqualTo(LogLineKind.Success));
            Assert.That(_service.ClassifyLogLine(line, overallSuccess: false), Is.EqualTo(LogLineKind.Neutral));
        });
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("Using solution zip: C:\\temp\\MySolution_1_0_0_0.zip")]
    public void ClassifyLogLine_LeavesOtherLinesNeutral(string line)
    {
        Assert.That(_service.ClassifyLogLine(line, overallSuccess: false), Is.EqualTo(LogLineKind.Neutral));
    }

    [TestCase("Branch used: feature/x", "log-line log-line--success")]
    [TestCase("git push failed.", "log-line log-line--error")]
    [TestCase("Checking branch", "log-line log-line--neutral")]
    public void GetLogLineClass_MapsEachKindToItsCssClass(string line, string expectedClass)
    {
        Assert.That(_service.GetLogLineClass(line, overallSuccess: false), Is.EqualTo(expectedClass));
    }

    [Test]
    public void FormatLogLineWithLinks_TurnsUrlsIntoSafeLinks()
    {
        var html = _service.FormatLogLineWithLinks("Pull request URL: https://dev.azure.com/org/_git/repo/pullrequest/88").Value;

        Assert.That(html, Is.EqualTo(
            "Pull request URL: <a href=\"https://dev.azure.com/org/_git/repo/pullrequest/88\" " +
            "target=\"_blank\" rel=\"noopener noreferrer\" class=\"log-link\">" +
            "https://dev.azure.com/org/_git/repo/pullrequest/88</a>"));
    }

    [Test]
    public void FormatLogLineWithLinks_KeepsPunctuationThatEndsTheSentence()
    {
        var html = _service.FormatLogLineWithLinks("See https://example.com/page.").Value;

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain("href=\"https://example.com/page\""));
            Assert.That(html, Does.EndWith("</a>."));
        });
    }

    [Test]
    public void FormatLogLineWithLinks_EncodesHtmlInScriptOutput()
    {
        var html = _service.FormatLogLineWithLinks("<script>alert('x')</script> & more").Value;

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Not.Contain("<script>"));
            Assert.That(html, Does.Contain("&lt;script&gt;"));
            Assert.That(html, Does.Contain("&amp; more"));
        });
    }

    [Test]
    public void FormatLogLineWithLinks_CannotBreakOutOfTheLinkAttribute()
    {
        var html = _service.FormatLogLineWithLinks("https://example.com/\"onmouseover=\"alert(1)").Value;

        Assert.That(html, Does.Not.Contain("\"onmouseover"));
    }

    [Test]
    public void FormatLogLineWithLinks_ShowsANonBreakingSpaceForEmptyLines()
    {
        Assert.That(_service.FormatLogLineWithLinks(string.Empty).Value, Is.EqualTo("&nbsp;"));
    }
}

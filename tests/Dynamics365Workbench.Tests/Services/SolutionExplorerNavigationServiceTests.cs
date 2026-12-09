using Dynamics365Workbench.Services.SolutionExplorer;
using Dynamics365Workbench.Services.SolutionExplorerNavigation;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Dynamics365Workbench.Tests.Services;

public class SolutionExplorerNavigationServiceTests
{
    private ISolutionExplorerCoreService _explorer = null!;
    private SolutionExplorerNavigationService _navigation = null!;

    [SetUp]
    public void SetUp()
    {
        _explorer = Substitute.For<ISolutionExplorerCoreService>();
        _navigation = new SolutionExplorerNavigationService(_explorer);
    }

    [Test]
    public void BuildSolutionExplorerHref_LinksToTheUnpackedFolder()
    {
        _explorer.TryGetSolutionsRelativePath(@"C:\repo\solutions\My Solution").Returns("My Solution");

        Assert.That(
            _navigation.BuildSolutionExplorerHref(@"C:\repo\solutions\My Solution"),
            Is.EqualTo("/solution-explorer?folder=My%20Solution"));
    }

    [Test]
    public void BuildSolutionExplorerHref_FallsBackToTheExplorerRoot_WhenTheFolderIsUnknown()
    {
        _explorer.TryGetSolutionsRelativePath(Arg.Any<string?>()).Returns((string?)null);

        Assert.That(_navigation.BuildSolutionExplorerHref("anything"), Is.EqualTo("/solution-explorer"));
    }

    [Test]
    public void GetLatestSolutionFolderRelativePath_ReturnsNull_WhenTheExplorerThrows()
    {
        _explorer.TryGetSolutionsRelativePath(Arg.Any<string?>()).Throws(new InvalidOperationException("no repo"));

        Assert.That(_navigation.GetLatestSolutionFolderRelativePath("anything"), Is.Null);
    }
}

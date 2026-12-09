using Dynamics365Workbench.Services.SolutionExplorer;
using Dynamics365Workbench.Tests.TestSupport;

namespace Dynamics365Workbench.Tests.Services;

/// <summary>
/// Runs against a small fake Power Platform ALM repo built in a temp folder.
/// </summary>
public class SolutionExplorerServiceTests
{
    private const string SolutionXml =
        "<ImportExportXml><SolutionManifest><UniqueName>V1DemoofApp</UniqueName><Version>1.0.0.0</Version></SolutionManifest></ImportExportXml>";

    private TempDirectory _repo = null!;
    private TempDirectory _contentRoot = null!;
    private SolutionExplorerService _explorer = null!;

    [SetUp]
    public void SetUp()
    {
        _repo = new TempDirectory();
        _contentRoot = new TempDirectory();

        _repo.WriteFile("solutions/V1DemoofApp/Other/Solution.xml", SolutionXml);
        _repo.WriteFile("solutions/V1DemoofApp/Entities/mo_Item/notes.txt", "line one\nline two\nline three");
        _repo.WriteFile("solutions/V3DemoofApp/Entities/mo_Item/notes.txt", "line one\nline 2\nline three\nline four");
        _repo.WriteFile("solutions/Worldcupentity/Other/Solution.xml", SolutionXml);
        _repo.WriteFile("outside-solutions.txt", "should never be reachable");

        _explorer = new SolutionExplorerService(
            TestFactory.AlmOptions(o => o.RepositoryRoot = _repo.Path),
            TestFactory.Environment(_contentRoot.Path));
    }

    [TearDown]
    public void TearDown()
    {
        _repo.Dispose();
        _contentRoot.Dispose();
    }

    [Test]
    public void GetDirectory_ListsTopLevelSolutionsAlphabetically()
    {
        var view = _explorer.GetDirectory(null);

        Assert.Multiple(() =>
        {
            Assert.That(view.Items.Select(i => i.Name), Is.EqualTo(new[] { "V1DemoofApp", "V3DemoofApp", "Worldcupentity" }));
            Assert.That(view.Items.All(i => i.IsDirectory && i.Kind == "Solution"), Is.True);
            Assert.That(view.Breadcrumbs.Single().Name, Is.EqualTo("solutions"));
        });
    }

    [Test]
    public void GetDirectory_ListsFoldersBeforeFiles_AndBuildsBreadcrumbs()
    {
        _repo.WriteFile("solutions/V1DemoofApp/readme.txt", "x");

        var view = _explorer.GetDirectory("V1DemoofApp");

        Assert.Multiple(() =>
        {
            Assert.That(view.Items.Select(i => i.Name), Is.EqualTo(new[] { "Entities", "Other", "readme.txt" }));
            Assert.That(view.Items.Single(i => i.Name == "Entities").Kind, Is.EqualTo("Entity folder"));
            Assert.That(view.Items.Single(i => i.Name == "Other").Kind, Is.EqualTo("Metadata folder"));
            Assert.That(view.Breadcrumbs.Select(b => b.RelativePath), Is.EqualTo(new[] { "", "V1DemoofApp" }));
        });
    }

    [Test]
    public void GetDirectory_AcceptsBackslashesAndExtraSlashes()
    {
        var view = _explorer.GetDirectory(@"\V1DemoofApp\Entities\");

        Assert.That(view.CurrentRelativePath, Is.EqualTo("V1DemoofApp/Entities"));
    }

    [TestCase("..")]
    [TestCase("../..")]
    [TestCase(@"V1DemoofApp\..\..")]
    public void GetDirectory_BlocksPathsOutsideTheSolutionsFolder(string relativePath)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => _explorer.GetDirectory(relativePath));

        Assert.That(exception!.Message, Is.EqualTo("Only paths inside the configured solutions folder can be opened."));
    }

    [Test]
    public void GetFilePreview_BlocksFilesOutsideTheSolutionsFolder()
    {
        Assert.Throws<InvalidOperationException>(() => _explorer.GetFilePreview("../outside-solutions.txt"));
    }

    [Test]
    public void GetDirectory_ExplainsAMissingRepositoryRoot()
    {
        var explorer = new SolutionExplorerService(TestFactory.AlmOptions(), TestFactory.Environment(_contentRoot.Path));

        var exception = Assert.Throws<InvalidOperationException>(() => explorer.GetDirectory(null));

        Assert.That(exception!.Message, Is.EqualTo("Set AlmAutomation:RepositoryRoot before opening the solution explorer."));
    }

    [Test]
    public void GetDirectory_ExplainsAMissingSolutionsFolder()
    {
        using var emptyRepo = new TempDirectory();
        var explorer = new SolutionExplorerService(
            TestFactory.AlmOptions(o => o.RepositoryRoot = emptyRepo.Path),
            TestFactory.Environment(_contentRoot.Path));

        Assert.Throws<DirectoryNotFoundException>(() => explorer.GetDirectory(null));
    }

    [Test]
    public void GetFilePreview_RecognisesTheSolutionManifest_AndTidiesTheXml()
    {
        var preview = _explorer.GetFilePreview("V1DemoofApp/Other/Solution.xml");

        Assert.Multiple(() =>
        {
            Assert.That(preview.IsXml, Is.True);
            Assert.That(preview.Kind, Is.EqualTo("Solution manifest"));
            Assert.That(preview.XmlPreview, Is.Not.Null);
            Assert.That(preview.ContentPreview, Does.Contain(Environment.NewLine), "The XML is pretty-printed over several lines.");
            Assert.That(preview.ContentPreview, Does.Contain("<UniqueName>V1DemoofApp</UniqueName>"));
        });
    }

    [Test]
    public void GetFilePreview_StillShowsXmlThatCannotBeParsed()
    {
        _repo.WriteFile("solutions/V1DemoofApp/Other/Broken.xml", "<root><unclosed></root>");

        var preview = _explorer.GetFilePreview("V1DemoofApp/Other/Broken.xml");

        Assert.Multiple(() =>
        {
            Assert.That(preview.IsXml, Is.True);
            Assert.That(preview.ContentPreview, Does.Contain("<unclosed>"));
        });
    }

    [Test]
    public void GetFilePreview_TruncatesVeryLargeFiles()
    {
        _repo.WriteFile("solutions/V1DemoofApp/big.txt", new string('a', 100_000));

        var preview = _explorer.GetFilePreview("V1DemoofApp/big.txt");

        Assert.Multiple(() =>
        {
            Assert.That(preview.SizeBytes, Is.EqualTo(100_000));
            Assert.That(preview.ContentPreview, Does.EndWith("[Preview truncated after 80,000 characters]")
                .Or.EndWith("[Preview truncated after 80.000 characters]"));
            Assert.That(preview.ContentPreview.Length, Is.LessThan(81_000));
        });
    }

    [Test]
    public void GetFilePreview_RejectsFolders()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => _explorer.GetFilePreview("V1DemoofApp/Other"));

        Assert.That(exception!.Message, Is.EqualTo("The selected path points to a folder, not a file."));
    }

    [Test]
    public void GetCompareCandidates_FindsTheSameFileInOtherSolutions()
    {
        var candidates = _explorer.GetCompareCandidates("V1DemoofApp/Other/Solution.xml");

        Assert.That(candidates.Select(c => c.RelativePath), Is.EqualTo(new[] { "Worldcupentity/Other/Solution.xml" }));
    }

    [Test]
    public void CompareFiles_CountsChangedAndAddedLines()
    {
        var comparison = _explorer.CompareFiles(
            "V1DemoofApp/Entities/mo_Item/notes.txt",
            "V3DemoofApp/Entities/mo_Item/notes.txt");

        Assert.Multiple(() =>
        {
            Assert.That(comparison.HasDifferences, Is.True);
            Assert.That(comparison.ChangedCount, Is.EqualTo(1), "line two became line 2");
            Assert.That(comparison.AddedCount, Is.EqualTo(1), "line four was added");
            Assert.That(comparison.RemovedCount, Is.EqualTo(0));
        });
    }

    [Test]
    public void CompareFiles_ReportsNoDifferences_ForIdenticalFiles()
    {
        var comparison = _explorer.CompareFiles(
            "V1DemoofApp/Other/Solution.xml",
            "Worldcupentity/Other/Solution.xml");

        Assert.That(comparison.HasDifferences, Is.False);
    }

    [Test]
    public void CompareFiles_CountsRemovedLines()
    {
        var comparison = _explorer.CompareFiles(
            "V3DemoofApp/Entities/mo_Item/notes.txt",
            "V1DemoofApp/Entities/mo_Item/notes.txt");

        Assert.That(comparison.RemovedCount, Is.EqualTo(1), "line four is missing on the right");
    }

    [Test]
    public void TryGetSolutionsRelativePath_ConvertsAnAbsolutePathInsideTheRepo()
    {
        var absolute = _repo.Combine("solutions/V1DemoofApp");

        Assert.That(_explorer.TryGetSolutionsRelativePath(absolute), Is.EqualTo("V1DemoofApp"));
    }

    [Test]
    public void TryGetSolutionsRelativePath_ReturnsNull_ForPathsOutsideTheRepo()
    {
        using var elsewhere = new TempDirectory();

        Assert.Multiple(() =>
        {
            Assert.That(_explorer.TryGetSolutionsRelativePath(elsewhere.Path), Is.Null);
            Assert.That(_explorer.TryGetSolutionsRelativePath(null), Is.Null);
        });
    }

    [Test]
    public void DeleteUnpackedTopLevelFolder_OnlyDeletesTopLevelFoldersInTheUnpackedRoot()
    {
        _contentRoot.WriteFile("App_Data/Unpacked/OldSolution/Other/Solution.xml", SolutionXml);

        Assert.Throws<InvalidOperationException>(() => _explorer.DeleteUnpackedTopLevelFolder("OldSolution/Other"));
        Assert.Throws<InvalidOperationException>(() => _explorer.DeleteUnpackedTopLevelFolder(""));
        Assert.That(Directory.Exists(_contentRoot.Combine("App_Data/Unpacked/OldSolution")), Is.True);

        var deleted = _explorer.DeleteUnpackedTopLevelFolder("OldSolution");

        Assert.Multiple(() =>
        {
            Assert.That(deleted, Is.EqualTo("OldSolution"));
            Assert.That(Directory.Exists(_contentRoot.Combine("App_Data/Unpacked/OldSolution")), Is.False);
            Assert.That(File.Exists(_repo.Combine("solutions/V1DemoofApp/Other/Solution.xml")), Is.True, "The ALM repo is never touched.");
        });
    }
}

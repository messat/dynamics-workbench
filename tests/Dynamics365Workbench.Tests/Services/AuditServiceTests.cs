using Dynamics365Workbench.Data;
using Dynamics365Workbench.Models;
using Dynamics365Workbench.Services.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dynamics365Workbench.Tests.Services;

/// <summary>
/// Uses the EF Core in-memory provider, so no SQL Server is needed.
/// </summary>
public class AuditServiceTests
{
    private AuditDbContext _db = null!;
    private AuditService _audit = null!;

    [SetUp]
    public void SetUp()
    {
        var options = new DbContextOptionsBuilder<AuditDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _db = new AuditDbContext(options);
        _audit = new AuditService(_db, NullLogger<AuditService>.Instance);
    }

    [TearDown]
    public void TearDown() => _db.Dispose();

    [Test]
    public async Task LogSolutionImportAsync_SavesTheRecordAndAssignsAnId()
    {
        var record = NewImport("V1DemoofApp");

        await _audit.LogSolutionImportAsync(record);

        var saved = await _db.SolutionImportAudits.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(saved.Id, Is.GreaterThan(0));
            Assert.That(saved.SolutionName, Is.EqualTo("V1DemoofApp"));
            Assert.That(saved.ImportStatus, Is.EqualTo("InProgress"));
            Assert.That(saved.ImportJobId, Is.EqualTo(record.ImportJobId));
        });
    }

    [Test]
    public async Task UpdateSolutionImportAsync_ChangesTheStatus()
    {
        var record = NewImport("V1DemoofApp");
        await _audit.LogSolutionImportAsync(record);

        await _audit.UpdateSolutionImportAsync(record.Id, "Success");

        var saved = await _db.SolutionImportAudits.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(saved.ImportStatus, Is.EqualTo("Success"));
            Assert.That(saved.ErrorMessage, Is.Null);
        });
    }

    [Test]
    public async Task UpdateSolutionImportAsync_StoresTheErrorMessageOnTimeout()
    {
        var record = NewImport("V1DemoofApp");
        await _audit.LogSolutionImportAsync(record);

        await _audit.UpdateSolutionImportAsync(record.Id, "Timeout", "Import did not complete within timeout period");

        var saved = await _db.SolutionImportAudits.SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(saved.ImportStatus, Is.EqualTo("Timeout"));
            Assert.That(saved.ErrorMessage, Is.EqualTo("Import did not complete within timeout period"));
        });
    }

    [Test]
    public void UpdateSolutionImportAsync_IgnoresAnUnknownId()
    {
        Assert.DoesNotThrowAsync(() => _audit.UpdateSolutionImportAsync(12345, "Success"));
    }

    private static SolutionImportAudit NewImport(string solutionName) => new()
    {
        ImportJobId = Guid.NewGuid(),
        UserId = "user@example.com",
        EnvironmentName = "Sandbox 1",
        EnvironmentUrl = "https://org.crm.dynamics.com",
        SolutionName = solutionName,
        ImportStatus = "InProgress",
    };
}

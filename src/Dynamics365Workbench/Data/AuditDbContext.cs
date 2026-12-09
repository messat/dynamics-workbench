using Dynamics365Workbench.Models;
using Microsoft.EntityFrameworkCore;

namespace Dynamics365Workbench.Data;

public class AuditDbContext : DbContext
{
    public AuditDbContext(DbContextOptions<AuditDbContext> options) : base(options) { }

    public DbSet<SolutionImportAudit> SolutionImportAudits { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<SolutionImportAudit>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();

            entity.Property(e => e.UserId).IsRequired().HasMaxLength(256);
            entity.Property(e => e.EnvironmentName).IsRequired().HasMaxLength(256);
            entity.Property(e => e.EnvironmentUrl).IsRequired().HasMaxLength(512);
            entity.Property(e => e.SolutionName).IsRequired().HasMaxLength(256);
            entity.Property(e => e.Timestamp).IsRequired();
            entity.Property(e => e.ImportStatus).IsRequired().HasMaxLength(50);
            entity.Property(e => e.ErrorMessage).HasMaxLength(2000);

            entity.HasIndex(e => e.UserId);
            entity.HasIndex(e => e.EnvironmentName);
            entity.HasIndex(e => e.Timestamp);
        });
    }
}

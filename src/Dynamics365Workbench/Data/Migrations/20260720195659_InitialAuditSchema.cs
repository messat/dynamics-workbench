using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dynamics365Workbench.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialAuditSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SolutionImportAudits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    EnvironmentName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    EnvironmentUrl = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    SolutionName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Timestamp = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ImportStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ErrorMessage = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SolutionImportAudits", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SolutionImportAudits_EnvironmentName",
                table: "SolutionImportAudits",
                column: "EnvironmentName");

            migrationBuilder.CreateIndex(
                name: "IX_SolutionImportAudits_Timestamp",
                table: "SolutionImportAudits",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_SolutionImportAudits_UserId",
                table: "SolutionImportAudits",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SolutionImportAudits");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dynamics365Workbench.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddImportJobIdToAudi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ImportJobId",
                table: "SolutionImportAudits",
                type: "uniqueidentifier",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ImportJobId",
                table: "SolutionImportAudits");
        }
    }
}

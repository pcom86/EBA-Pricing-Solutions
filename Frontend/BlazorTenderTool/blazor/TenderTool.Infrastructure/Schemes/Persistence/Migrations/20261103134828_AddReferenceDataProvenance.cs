using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TenderTool.Infrastructure.Schemes.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReferenceDataProvenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SourceChecksum",
                table: "ReferenceDataVersions",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceName",
                table: "ReferenceDataVersions",
                type: "TEXT",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceSchemaVersion",
                table: "ReferenceDataVersions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceType",
                table: "ReferenceDataVersions",
                type: "TEXT",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReferenceDataVersions_SourceChecksum",
                table: "ReferenceDataVersions",
                column: "SourceChecksum");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReferenceDataVersions_SourceChecksum",
                table: "ReferenceDataVersions");

            migrationBuilder.DropColumn(
                name: "SourceChecksum",
                table: "ReferenceDataVersions");

            migrationBuilder.DropColumn(
                name: "SourceName",
                table: "ReferenceDataVersions");

            migrationBuilder.DropColumn(
                name: "SourceSchemaVersion",
                table: "ReferenceDataVersions");

            migrationBuilder.DropColumn(
                name: "SourceType",
                table: "ReferenceDataVersions");
        }
    }
}

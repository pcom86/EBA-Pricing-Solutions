using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TenderTool.Infrastructure.Schemes.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialReferenceData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CommissionBands",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CommissionScale = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    NormalizedCommissionScale = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Intermediary = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    NormalizedIntermediary = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    BandNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    Rate = table.Column<decimal>(type: "TEXT", precision: 18, scale: 8, nullable: false),
                    Threshold = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ModifiedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ConcurrencyToken = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommissionBands", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DoerCheckerAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Role = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    NormalizedRole = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    QuoteType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    NormalizedQuoteType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    NormalizedName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    DisplayOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ModifiedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ConcurrencyToken = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoerCheckerAssignments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReferenceDataAudits",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EntityType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    EntityId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Operation = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    BeforeJson = table.Column<string>(type: "TEXT", nullable: true),
                    AfterJson = table.Column<string>(type: "TEXT", nullable: true),
                    ActorId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ChangeReason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferenceDataAudits", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReferenceDataSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EffectiveDataMinimumDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    CalculationMinimumDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    CommencementMinimumDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ModifiedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ConcurrencyToken = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferenceDataSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReferenceDataVersions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Version = table.Column<long>(type: "INTEGER", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    PublishedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ChangeReason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferenceDataVersions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReferenceOptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    List = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Value = table.Column<string>(type: "TEXT", maxLength: 250, nullable: false),
                    NormalizedValue = table.Column<string>(type: "TEXT", maxLength: 250, nullable: false),
                    DisplayOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ModifiedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ConcurrencyToken = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferenceOptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SecondaryIndustries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    PrimaryIndustryId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Value = table.Column<string>(type: "TEXT", maxLength: 250, nullable: false),
                    NormalizedValue = table.Column<string>(type: "TEXT", maxLength: 250, nullable: false),
                    DisplayOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ModifiedBy = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    ConcurrencyToken = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecondaryIndustries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SecondaryIndustries_ReferenceOptions_PrimaryIndustryId",
                        column: x => x.PrimaryIndustryId,
                        principalTable: "ReferenceOptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CommissionBands_NormalizedCommissionScale_NormalizedIntermediary_BandNumber",
                table: "CommissionBands",
                columns: new[] { "NormalizedCommissionScale", "NormalizedIntermediary", "BandNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DoerCheckerAssignments_NormalizedRole_NormalizedQuoteType_NormalizedName",
                table: "DoerCheckerAssignments",
                columns: new[] { "NormalizedRole", "NormalizedQuoteType", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReferenceDataAudits_EntityType_EntityId",
                table: "ReferenceDataAudits",
                columns: new[] { "EntityType", "EntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReferenceDataAudits_OccurredAt",
                table: "ReferenceDataAudits",
                column: "OccurredAt");

            migrationBuilder.CreateIndex(
                name: "IX_ReferenceDataVersions_Version",
                table: "ReferenceDataVersions",
                column: "Version",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReferenceOptions_List_IsActive_DisplayOrder",
                table: "ReferenceOptions",
                columns: new[] { "List", "IsActive", "DisplayOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_ReferenceOptions_List_NormalizedValue",
                table: "ReferenceOptions",
                columns: new[] { "List", "NormalizedValue" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SecondaryIndustries_PrimaryIndustryId_NormalizedValue",
                table: "SecondaryIndustries",
                columns: new[] { "PrimaryIndustryId", "NormalizedValue" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CommissionBands");

            migrationBuilder.DropTable(
                name: "DoerCheckerAssignments");

            migrationBuilder.DropTable(
                name: "ReferenceDataAudits");

            migrationBuilder.DropTable(
                name: "ReferenceDataSettings");

            migrationBuilder.DropTable(
                name: "ReferenceDataVersions");

            migrationBuilder.DropTable(
                name: "SecondaryIndustries");

            migrationBuilder.DropTable(
                name: "ReferenceOptions");
        }
    }
}

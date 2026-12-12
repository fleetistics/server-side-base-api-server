using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    // Step 7, area OrgStructure: org_transfer_kind (ref, seeded) and org_transfer (transfers and loans; all FKs Restrict, see the entity). New tables only, nothing existing is changed.
    /// <inheritdoc />
    public partial class CreateOrgTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "org_transfer_kind",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_org_transfer_kind", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "org_transfer",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    AssetId = table.Column<int>(type: "integer", nullable: true),
                    UserId = table.Column<int>(type: "integer", nullable: true),
                    FromOrgUnitId = table.Column<int>(type: "integer", nullable: true),
                    ToOrgUnitId = table.Column<int>(type: "integer", nullable: false),
                    Until = table.Column<DateOnly>(type: "date", nullable: true),
                    Reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReturnedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReturnedByUserId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_org_transfer", x => x.Id);
                    table.CheckConstraint("CK_org_transfer_different_units", "\"FromOrgUnitId\" IS NULL OR \"FromOrgUnitId\" <> \"ToOrgUnitId\"");
                    table.CheckConstraint("CK_org_transfer_from_required", "\"FromOrgUnitId\" IS NOT NULL OR (\"AssetId\" IS NOT NULL AND \"KindId\" = 1)");
                    table.CheckConstraint("CK_org_transfer_loan_has_until", "\"KindId\" <> 2 OR \"Until\" IS NOT NULL");
                    table.CheckConstraint("CK_org_transfer_one_item", "(\"AssetId\" IS NULL) <> (\"UserId\" IS NULL)");
                    table.CheckConstraint("CK_org_transfer_return_fields", "(\"ReturnedDate\" IS NULL) = (\"ReturnedByUserId\" IS NULL) AND (\"ReturnedDate\" IS NULL OR \"KindId\" = 2)");
                    table.CheckConstraint("CK_org_transfer_until_loan_only", "\"Until\" IS NULL OR \"KindId\" = 2");
                    table.CheckConstraint("CK_org_transfer_user_is_transfer", "\"UserId\" IS NULL OR \"KindId\" = 1");
                    table.ForeignKey(
                        name: "FK_org_transfer_asset_company_asset_AssetId",
                        column: x => x.AssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_transfer_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_transfer_org_transfer_kind_KindId",
                        column: x => x.KindId,
                        principalTable: "org_transfer_kind",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_transfer_org_unit_FromOrgUnitId",
                        column: x => x.FromOrgUnitId,
                        principalTable: "org_unit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_transfer_org_unit_ToOrgUnitId",
                        column: x => x.ToOrgUnitId,
                        principalTable: "org_unit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_transfer_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_transfer_user_ReturnedByUserId",
                        column: x => x.ReturnedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_org_transfer_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "org_transfer_kind",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Transfer" },
                    { (short)2, "Loan" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_org_transfer_AssetId",
                table: "org_transfer",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_org_transfer_CompanyId_Id",
                table: "org_transfer",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_org_transfer_CreatedByUserId",
                table: "org_transfer",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_org_transfer_FromOrgUnitId",
                table: "org_transfer",
                column: "FromOrgUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_org_transfer_KindId",
                table: "org_transfer",
                column: "KindId");

            migrationBuilder.CreateIndex(
                name: "IX_org_transfer_ReturnedByUserId",
                table: "org_transfer",
                column: "ReturnedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_org_transfer_ToOrgUnitId",
                table: "org_transfer",
                column: "ToOrgUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_org_transfer_UserId",
                table: "org_transfer",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "UX_org_transfer_active_loan",
                table: "org_transfer",
                column: "AssetId",
                unique: true,
                filter: "\"KindId\" = 2 AND \"ReturnedDate\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The model differ filters out drops, so they are written here. Indexes, checks, FKs and the LatestUpdate trigger go with the tables.
            migrationBuilder.DropTable(name: "org_transfer");

            migrationBuilder.DropTable(name: "org_transfer_kind");
        }
    }
}

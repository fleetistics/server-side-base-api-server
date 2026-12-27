using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddExpenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fleet_expense",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    ExpenseDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Item = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Vendor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Job = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Tip = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Tax = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Miles = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    MileageRate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: true),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    IsReimbursable = table.Column<bool>(type: "boolean", nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DecidedByUserId = table.Column<int>(type: "integer", nullable: true),
                    DecidedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_expense", x => x.Id);
                    table.CheckConstraint("CK_fleet_expense_category", "\"CategoryId\" BETWEEN 1 AND 14");
                    table.CheckConstraint("CK_fleet_expense_kind", "\"KindId\" BETWEEN 1 AND 2");
                    table.CheckConstraint("CK_fleet_expense_status", "\"StatusId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_fleet_expense_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_expense_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_expense_user_DecidedByUserId",
                        column: x => x.DecidedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_expense_counter",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    LastNumber = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_expense_counter", x => x.CompanyId);
                    table.ForeignKey(
                        name: "FK_fleet_expense_counter_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_expense_asset",
                columns: table => new
                {
                    ExpenseId = table.Column<int>(type: "integer", nullable: false),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: false),
                    Share = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_expense_asset", x => new { x.ExpenseId, x.CompanyAssetId });
                    table.ForeignKey(
                        name: "FK_fleet_expense_asset_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_expense_asset_fleet_expense_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "fleet_expense",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_expense_change",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ExpenseId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FromStatusId = table.Column<short>(type: "smallint", nullable: true),
                    ToStatusId = table.Column<short>(type: "smallint", nullable: true),
                    FromTotal = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    ToTotal = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    AddedAssetIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    RemovedAssetIds = table.Column<int[]>(type: "integer[]", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ChangedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_expense_change", x => x.Id);
                    table.CheckConstraint("CK_fleet_expense_change_kind", "\"KindId\" BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_fleet_expense_change_fleet_expense_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "fleet_expense",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_expense_change_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_expense_file",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ExpenseId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FileName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    OriginalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_expense_file", x => x.Id);
                    table.CheckConstraint("CK_fleet_expense_file_kind", "\"KindId\" IN (1, 3)");
                    table.ForeignKey(
                        name: "FK_fleet_expense_file_fleet_expense_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "fleet_expense",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_expense_file_user_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_awaiting",
                table: "fleet_expense",
                column: "CompanyId",
                filter: "\"StatusId\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_CompanyId_ExpenseDate",
                table: "fleet_expense",
                columns: new[] { "CompanyId", "ExpenseDate" });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_CompanyId_Number",
                table: "fleet_expense",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_CreatedByUserId",
                table: "fleet_expense",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_DecidedByUserId",
                table: "fleet_expense",
                column: "DecidedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_asset_CompanyAssetId",
                table: "fleet_expense_asset",
                column: "CompanyAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_change_ChangedByUserId",
                table: "fleet_expense_change",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_change_ExpenseId",
                table: "fleet_expense_change",
                column: "ExpenseId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_file_ExpenseId",
                table: "fleet_expense_file",
                column: "ExpenseId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_file_FileName",
                table: "fleet_expense_file",
                column: "FileName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_expense_file_UploadedByUserId",
                table: "fleet_expense_file",
                column: "UploadedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

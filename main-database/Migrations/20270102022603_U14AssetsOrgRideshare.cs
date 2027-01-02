using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class U14AssetsOrgRideshare : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "City",
                table: "org_unit",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "org_unit",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Street",
                table: "org_unit",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Zip",
                table: "org_unit",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyLeasePayment",
                table: "asset_company_asset",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyPayment",
                table: "asset_company_asset",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PhotoFileName",
                table: "asset_company_asset",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "StateId",
                table: "asset_company_asset",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SupportCaseId",
                table: "ai_bart_entry",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "asset_state",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asset_state", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_breakdown_contact",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    WhenToCall = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Phone = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_breakdown_contact", x => x.Id);
                    table.CheckConstraint("CK_rideshare_breakdown_contact_Position", "\"Position\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_rideshare_breakdown_contact_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_breakdown_help",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    WhatToDo = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    SavedByUserId = table.Column<int>(type: "integer", nullable: false),
                    SavedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_breakdown_help", x => x.CompanyId);
                    table.ForeignKey(
                        name: "FK_rideshare_breakdown_help_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_breakdown_help_user_SavedByUserId",
                        column: x => x.SavedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_key_box",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Serial = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SerialKey = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Code = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: true),
                    RemovedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_key_box", x => x.Id);
                    table.ForeignKey(
                        name: "FK_rideshare_key_box_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_key_box_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rideshare_key_box_move",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    KeyBoxId = table.Column<int>(type: "integer", nullable: false),
                    FromAssetId = table.Column<int>(type: "integer", nullable: true),
                    ToAssetId = table.Column<int>(type: "integer", nullable: true),
                    ByUserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rideshare_key_box_move", x => x.Id);
                    table.ForeignKey(
                        name: "FK_rideshare_key_box_move_asset_company_asset_FromAssetId",
                        column: x => x.FromAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_key_box_move_asset_company_asset_ToAssetId",
                        column: x => x.ToAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_key_box_move_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_key_box_move_rideshare_key_box_KeyBoxId",
                        column: x => x.KeyBoxId,
                        principalTable: "rideshare_key_box",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_rideshare_key_box_move_user_ByUserId",
                        column: x => x.ByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "asset_state",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Operational" },
                    { (short)2, "Out of Service" },
                    { (short)3, "End of Life" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_asset_company_asset_StateId",
                table: "asset_company_asset",
                column: "StateId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_SupportCaseId",
                table: "ai_bart_entry",
                column: "SupportCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_breakdown_contact_CompanyId_Position",
                table: "rideshare_breakdown_contact",
                columns: new[] { "CompanyId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_breakdown_help_SavedByUserId",
                table: "rideshare_breakdown_help",
                column: "SavedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_key_box_CompanyAssetId",
                table: "rideshare_key_box",
                column: "CompanyAssetId",
                unique: true,
                filter: "\"CompanyAssetId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_key_box_CompanyId_SerialKey",
                table: "rideshare_key_box",
                columns: new[] { "CompanyId", "SerialKey" },
                unique: true,
                filter: "\"RemovedDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_key_box_move_ByUserId",
                table: "rideshare_key_box_move",
                column: "ByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_key_box_move_CompanyId_KeyBoxId",
                table: "rideshare_key_box_move",
                columns: new[] { "CompanyId", "KeyBoxId" });

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_key_box_move_FromAssetId",
                table: "rideshare_key_box_move",
                column: "FromAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_key_box_move_KeyBoxId",
                table: "rideshare_key_box_move",
                column: "KeyBoxId");

            migrationBuilder.CreateIndex(
                name: "IX_rideshare_key_box_move_ToAssetId",
                table: "rideshare_key_box_move",
                column: "ToAssetId");

            migrationBuilder.AddForeignKey(
                name: "FK_ai_bart_entry_support_case_SupportCaseId",
                table: "ai_bart_entry",
                column: "SupportCaseId",
                principalTable: "support_case",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_asset_company_asset_asset_state_StateId",
                table: "asset_company_asset",
                column: "StateId",
                principalTable: "asset_state",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ai_bart_entry_support_case_SupportCaseId",
                table: "ai_bart_entry");

            migrationBuilder.DropForeignKey(
                name: "FK_asset_company_asset_asset_state_StateId",
                table: "asset_company_asset");

            migrationBuilder.DropIndex(
                name: "IX_asset_company_asset_StateId",
                table: "asset_company_asset");

            migrationBuilder.DropIndex(
                name: "IX_ai_bart_entry_SupportCaseId",
                table: "ai_bart_entry");
        }
    }
}

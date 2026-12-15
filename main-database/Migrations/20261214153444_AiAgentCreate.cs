using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AiAgentCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_agent_mode",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_agent_mode", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ai_agent_run_status",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_agent_run_status", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ai_agent_topic",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_agent_topic", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ai_company_setting",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    FuelPricePerGallon = table.Column<decimal>(type: "numeric(8,3)", precision: 8, scale: 3, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_company_setting", x => x.Id);
                    table.CheckConstraint("CK_ai_company_setting_fuel_price", "\"FuelPricePerGallon\" IS NULL OR (\"FuelPricePerGallon\" > 0 AND \"FuelPricePerGallon\" < 100)");
                    table.ForeignKey(
                        name: "FK_ai_company_setting_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ai_agent_run",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    ModeId = table.Column<short>(type: "smallint", nullable: true),
                    Credits = table.Column<int>(type: "integer", nullable: false),
                    Label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    SkillKeys = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AnswerJson = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: true),
                    AiRequestId = table.Column<long>(type: "bigint", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_agent_run", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ai_agent_run_ai_agent_mode_ModeId",
                        column: x => x.ModeId,
                        principalTable: "ai_agent_mode",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_agent_run_ai_agent_run_status_StatusId",
                        column: x => x.StatusId,
                        principalTable: "ai_agent_run_status",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_agent_run_ai_request_AiRequestId",
                        column: x => x.AiRequestId,
                        principalTable: "ai_request",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_agent_run_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_agent_run_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ai_agent_skill",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    SkillKey = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TopicId = table.Column<short>(type: "smallint", nullable: false),
                    Triggers = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    SkillMd = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    IsCustom = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_agent_skill", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ai_agent_skill_ai_agent_topic_TopicId",
                        column: x => x.TopicId,
                        principalTable: "ai_agent_topic",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_agent_skill_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "ai_agent_mode",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Model" },
                    { (short)2, "Fallback" }
                });

            migrationBuilder.InsertData(
                table: "ai_agent_run_status",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Held" },
                    { (short)2, "Done" },
                    { (short)3, "Released" }
                });

            migrationBuilder.InsertData(
                table: "ai_agent_topic",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Savings finder" },
                    { (short)2, "Fleet & fuel" },
                    { (short)3, "Employees" },
                    { (short)4, "Inventory" },
                    { (short)5, "Jobs & revenue" },
                    { (short)6, "Support cases" },
                    { (short)7, "Training" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_agent_run_AiRequestId",
                table: "ai_agent_run",
                column: "AiRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_agent_run_CompanyId_CreationDate",
                table: "ai_agent_run",
                columns: new[] { "CompanyId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_agent_run_ModeId",
                table: "ai_agent_run",
                column: "ModeId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_agent_run_StatusId",
                table: "ai_agent_run",
                column: "StatusId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_agent_run_UserId",
                table: "ai_agent_run",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_agent_skill_CompanyId_SkillKey",
                table: "ai_agent_skill",
                columns: new[] { "CompanyId", "SkillKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_agent_skill_TopicId",
                table: "ai_agent_skill",
                column: "TopicId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_company_setting_CompanyId",
                table: "ai_company_setting",
                column: "CompanyId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

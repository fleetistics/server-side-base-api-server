using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AiAssistanceCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_assistant",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_assistant", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ai_request_outcome",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_request_outcome", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ai_request",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AssistantId = table.Column<short>(type: "smallint", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Question = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    OutcomeId = table.Column<short>(type: "smallint", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Provider = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    PromptVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ModelCalls = table.Column<short>(type: "smallint", nullable: false),
                    InputTokens = table.Column<int>(type: "integer", nullable: false),
                    OutputTokens = table.Column<int>(type: "integer", nullable: false),
                    ElapsedMs = table.Column<int>(type: "integer", nullable: false),
                    MaskCount = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_request", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ai_request_ai_assistant_AssistantId",
                        column: x => x.AssistantId,
                        principalTable: "ai_assistant",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_request_ai_request_outcome_OutcomeId",
                        column: x => x.OutcomeId,
                        principalTable: "ai_request_outcome",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_request_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_request_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "ai_assistant",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Ask Bart" },
                    { (short)2, "AI Agent" }
                });

            migrationBuilder.InsertData(
                table: "ai_request_outcome",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Model answer" },
                    { (short)2, "Verified" },
                    { (short)3, "Built-in" },
                    { (short)4, "Fallback" },
                    { (short)5, "Failed" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_request_AssistantId_CompanyId_CreationDate",
                table: "ai_request",
                columns: new[] { "AssistantId", "CompanyId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_request_CompanyId_CreationDate",
                table: "ai_request",
                columns: new[] { "CompanyId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_request_CreationDate",
                table: "ai_request",
                column: "CreationDate");

            migrationBuilder.CreateIndex(
                name: "IX_ai_request_OutcomeId",
                table: "ai_request",
                column: "OutcomeId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_request_UserId",
                table: "ai_request",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

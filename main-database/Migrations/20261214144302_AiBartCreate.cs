using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AiBartCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_bart_entry_kind",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_bart_entry_kind", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ai_bart_rating",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_bart_rating", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ai_bart_source",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_bart_source", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ai_bart_entry",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    ConversationId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    Query = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Response = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    SourceId = table.Column<short>(type: "smallint", nullable: false),
                    RatingId = table.Column<short>(type: "smallint", nullable: true),
                    ScreenPath = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    TargetLabel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TopicId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    AiRequestId = table.Column<long>(type: "bigint", nullable: true),
                    CorrectionText = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    CorrectionByUserId = table.Column<int>(type: "integer", nullable: true),
                    CorrectionDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CorrectionTrain = table.Column<bool>(type: "boolean", nullable: false),
                    CorrectionCompanyId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_bart_entry", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ai_bart_entry_ai_bart_entry_kind_KindId",
                        column: x => x.KindId,
                        principalTable: "ai_bart_entry_kind",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_bart_entry_ai_bart_rating_RatingId",
                        column: x => x.RatingId,
                        principalTable: "ai_bart_rating",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_bart_entry_ai_bart_source_SourceId",
                        column: x => x.SourceId,
                        principalTable: "ai_bart_source",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_bart_entry_ai_request_AiRequestId",
                        column: x => x.AiRequestId,
                        principalTable: "ai_request",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_bart_entry_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_bart_entry_company_CorrectionCompanyId",
                        column: x => x.CorrectionCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_bart_entry_user_CorrectionByUserId",
                        column: x => x.CorrectionByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_bart_entry_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "ai_bart_entry_kind",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Question" },
                    { (short)2, "Action" }
                });

            migrationBuilder.InsertData(
                table: "ai_bart_rating",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Thumbs up" },
                    { (short)2, "Thumbs down" }
                });

            migrationBuilder.InsertData(
                table: "ai_bart_source",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Verified" },
                    { (short)2, "AI" },
                    { (short)3, "Built-in" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_AiRequestId",
                table: "ai_bart_entry",
                column: "AiRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_CompanyId_CreationDate",
                table: "ai_bart_entry",
                columns: new[] { "CompanyId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_ConversationId_CreationDate",
                table: "ai_bart_entry",
                columns: new[] { "ConversationId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_CorrectionByUserId",
                table: "ai_bart_entry",
                column: "CorrectionByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_CorrectionCompanyId",
                table: "ai_bart_entry",
                column: "CorrectionCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_CorrectionDate",
                table: "ai_bart_entry",
                column: "CorrectionDate",
                filter: "\"CorrectionText\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_CreationDate",
                table: "ai_bart_entry",
                column: "CreationDate");

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_KindId",
                table: "ai_bart_entry",
                column: "KindId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_RatingId",
                table: "ai_bart_entry",
                column: "RatingId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_SourceId",
                table: "ai_bart_entry",
                column: "SourceId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_bart_entry_UserId",
                table: "ai_bart_entry",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

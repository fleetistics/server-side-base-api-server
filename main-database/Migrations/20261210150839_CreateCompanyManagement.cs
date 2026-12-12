using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CreateCompanyManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cmp_broadcast",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    SenderUserId = table.Column<int>(type: "integer", nullable: false),
                    UserMessageId = table.Column<int>(type: "integer", nullable: false),
                    Message = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    RecipientCount = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cmp_broadcast", x => x.Id);
                    table.CheckConstraint("CK_cmp_broadcast_message_not_blank", "char_length(btrim(\"Message\")) > 0");
                    table.CheckConstraint("CK_cmp_broadcast_recipients", "\"RecipientCount\" >= 1");
                    table.ForeignKey(
                        name: "FK_cmp_broadcast_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cmp_broadcast_user_SenderUserId",
                        column: x => x.SenderUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cmp_broadcast_user_message_UserMessageId",
                        column: x => x.UserMessageId,
                        principalTable: "user_message",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cmp_canned_message",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, collation: "case_insensitive"),
                    Message = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cmp_canned_message", x => x.Id);
                    table.CheckConstraint("CK_cmp_canned_message_message_not_blank", "char_length(btrim(\"Message\")) > 0");
                    table.CheckConstraint("CK_cmp_canned_message_title_not_blank", "char_length(btrim(\"Title\")) > 0");
                    table.ForeignKey(
                        name: "FK_cmp_canned_message_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cmp_kpi_goal",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cmp_kpi_goal", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cmp_link",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ExpirationDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cmp_link", x => x.Id);
                    table.CheckConstraint("CK_cmp_link_expiration_range", "\"ExpirationDate\" IS NULL OR \"ExpirationDate\" BETWEEN '1900-01-01' AND '2199-12-31'");
                    table.CheckConstraint("CK_cmp_link_name_not_blank", "char_length(btrim(\"Name\")) > 0");
                    table.CheckConstraint("CK_cmp_link_url", "\"Url\" ~* '^https?://[^/?#[:space:]]'");
                    table.ForeignKey(
                        name: "FK_cmp_link_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cmp_kpi_standard",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    KpiKey = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    GoalId = table.Column<short>(type: "smallint", nullable: false),
                    NumberValue = table.Column<double>(type: "double precision", nullable: true),
                    TimeValue = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cmp_kpi_standard", x => x.Id);
                    table.CheckConstraint("CK_cmp_kpi_standard_number_range", "\"NumberValue\" IS NULL OR (\"NumberValue\" >= 0 AND \"NumberValue\" <= 1000000000)");
                    table.CheckConstraint("CK_cmp_kpi_standard_one_value", "\"NumberValue\" IS NULL OR \"TimeValue\" IS NULL");
                    table.ForeignKey(
                        name: "FK_cmp_kpi_standard_cmp_kpi_goal_GoalId",
                        column: x => x.GoalId,
                        principalTable: "cmp_kpi_goal",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cmp_kpi_standard_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "cmp_kpi_goal",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "At least" },
                    { (short)2, "At most" },
                    { (short)3, "Target" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_cmp_broadcast_company",
                table: "cmp_broadcast",
                columns: new[] { "CompanyId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_cmp_broadcast_SenderUserId",
                table: "cmp_broadcast",
                column: "SenderUserId");

            migrationBuilder.CreateIndex(
                name: "UX_cmp_broadcast_message",
                table: "cmp_broadcast",
                column: "UserMessageId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_cmp_canned_message_title",
                table: "cmp_canned_message",
                columns: new[] { "CompanyId", "Title" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cmp_kpi_standard_GoalId",
                table: "cmp_kpi_standard",
                column: "GoalId");

            migrationBuilder.CreateIndex(
                name: "UX_cmp_kpi_standard_kpi",
                table: "cmp_kpi_standard",
                columns: new[] { "CompanyId", "KpiKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cmp_link_CompanyId",
                table: "cmp_link",
                column: "CompanyId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The model differ filters out drops, so they are written here. Indexes, checks, FKs and the LatestUpdate trigger go with the tables.
            migrationBuilder.DropTable(name: "cmp_broadcast");

            migrationBuilder.DropTable(name: "cmp_link");

            migrationBuilder.DropTable(name: "cmp_kpi_standard");

            migrationBuilder.DropTable(name: "cmp_canned_message");

            migrationBuilder.DropTable(name: "cmp_kpi_goal");
        }
    }
}

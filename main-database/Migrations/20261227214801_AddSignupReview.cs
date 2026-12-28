using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddSignupReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "signup_competitor_domain",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Domain = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_signup_competitor_domain", x => x.Id);
                    table.ForeignKey(
                        name: "FK_signup_competitor_domain_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "signup_review",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    PreviousUserStatusId = table.Column<short>(type: "smallint", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DecidedByUserId = table.Column<int>(type: "integer", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_signup_review", x => x.Id);
                    table.CheckConstraint("CK_signup_review_status", "\"StatusId\" BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_signup_review_user_DecidedByUserId",
                        column: x => x.DecidedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_signup_review_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "signup_review_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    Text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_signup_review_event", x => x.Id);
                    table.ForeignKey(
                        name: "FK_signup_review_event_user_ByUserId",
                        column: x => x.ByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_signup_review_event_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "signup_review_start",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    LastUserId = table.Column<int>(type: "integer", nullable: false),
                    StartDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_signup_review_start", x => x.Id);
                });

            // Signup review lists the registrations after this row. Written here and never by code: the newest user now, 0 when there is none.
            migrationBuilder.Sql("""
                INSERT INTO signup_review_start ("Id", "LastUserId", "StartDate")
                SELECT 1, COALESCE(MAX("Id"), 0), now() FROM "user";
                """);

            migrationBuilder.InsertData(
                table: "audit_action_type",
                columns: new[] { "Id", "CategoryId", "Name" },
                values: new object[,]
                {
                    { (short)49, (short)3, "Signup approved" },
                    { (short)50, (short)3, "Signup blocked" },
                    { (short)51, (short)3, "Signup unblocked" },
                    { (short)52, (short)2, "Signup review settings changed" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_signup_competitor_domain_CreatedByUserId",
                table: "signup_competitor_domain",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_signup_competitor_domain",
                table: "signup_competitor_domain",
                column: "Domain",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_signup_review_DecidedByUserId",
                table: "signup_review",
                column: "DecidedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_signup_review_user",
                table: "signup_review",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_signup_review_event_ByUserId",
                table: "signup_review_event",
                column: "ByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_signup_review_event_user",
                table: "signup_review_event",
                columns: new[] { "UserId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)49);

            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)50);

            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)51);

            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)52);
        }
    }
}

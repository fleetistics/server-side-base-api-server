using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddJobQuotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "job_quote_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_quote_event", x => x.Id);
                    table.CheckConstraint("CK_job_quote_event_TypeId", "\"TypeId\" BETWEEN 1 AND 6");
                    table.ForeignKey(
                        name: "FK_job_quote_event_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_quote_event_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job_quote_info",
                columns: table => new
                {
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Item = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RequestId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_quote_info", x => x.DocumentId);
                    table.ForeignKey(
                        name: "FK_job_quote_info_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_quote_info_job_request_RequestId",
                        column: x => x.RequestId,
                        principalTable: "job_request",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "bill_document_context",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)2, "Job" });

            migrationBuilder.CreateIndex(
                name: "IX_job_quote_event_DocumentId",
                table: "job_quote_event",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_job_quote_event_UserId",
                table: "job_quote_event",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_job_quote_info_RequestId",
                table: "job_quote_info",
                column: "RequestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}

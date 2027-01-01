using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice");

            migrationBuilder.CreateTable(
                name: "bill_payment_detail",
                columns: table => new
                {
                    PaymentId = table.Column<int>(type: "integer", nullable: false),
                    CardBrand = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Last4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    AuthorizationCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    TraceNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    BankName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CheckNumber = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    CheckDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReceiptNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_payment_detail", x => x.PaymentId);
                    table.CheckConstraint("CK_bill_payment_detail_Last4", "\"Last4\" IS NULL OR \"Last4\" ~ '^[0-9]{4}$'");
                    table.ForeignKey(
                        name: "FK_bill_payment_detail_bill_payment_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "bill_payment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_document_info",
                columns: table => new
                {
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    OwnerUserId = table.Column<int>(type: "integer", nullable: false),
                    OpportunityId = table.Column<int>(type: "integer", nullable: true),
                    QuoteId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_document_info", x => x.DocumentId);
                    table.ForeignKey(
                        name: "FK_sales_document_info_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_document_info_bill_document_QuoteId",
                        column: x => x.QuoteId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_document_info_sales_opportunity_OpportunityId",
                        column: x => x.OpportunityId,
                        principalTable: "sales_opportunity",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_sales_document_info_user_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_quote_event",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_quote_event", x => x.Id);
                    table.CheckConstraint("CK_sales_quote_event_TypeId", "\"TypeId\" BETWEEN 1 AND 6");
                    table.ForeignKey(
                        name: "FK_sales_quote_event_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_quote_event_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "bill_document_context",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)3, "Sales" });

            migrationBuilder.InsertData(
                table: "bill_payment_method",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)7, "Wire" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice",
                sql: "\"EventId\" BETWEEN 1 AND 6");

            migrationBuilder.CreateIndex(
                name: "IX_sales_document_info_OpportunityId",
                table: "sales_document_info",
                column: "OpportunityId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_document_info_OwnerUserId",
                table: "sales_document_info",
                column: "OwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_document_info_QuoteId",
                table: "sales_document_info",
                column: "QuoteId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sales_quote_event_DocumentId",
                table: "sales_quote_event",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_quote_event_UserId",
                table: "sales_quote_event",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice");

            migrationBuilder.DeleteData(
                table: "bill_document_context",
                keyColumn: "Id",
                keyValue: (short)3);

            migrationBuilder.DeleteData(
                table: "bill_payment_method",
                keyColumn: "Id",
                keyValue: (short)7);

            migrationBuilder.AddCheckConstraint(
                name: "CK_company_notice_event",
                table: "company_notice",
                sql: "\"EventId\" BETWEEN 1 AND 5");
        }
    }
}

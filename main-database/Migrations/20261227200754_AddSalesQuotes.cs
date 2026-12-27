using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddSalesQuotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bill_order_line_progress",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LineId = table.Column<int>(type: "integer", nullable: false),
                    ShippedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Carrier = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    TrackingNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DeliveredDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DoneDate = table.Column<DateOnly>(type: "date", nullable: true),
                    BillingEnabledDate = table.Column<DateOnly>(type: "date", nullable: true),
                    BillingStartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    FirstDaysBilled = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_order_line_progress", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_order_line_progress_bill_document_line_LineId",
                        column: x => x.LineId,
                        principalTable: "bill_document_line",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_order_line_progress_user_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_quote_revision",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    RevisionNo = table.Column<int>(type: "integer", nullable: false),
                    SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SentByUserId = table.Column<int>(type: "integer", nullable: false),
                    Message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Changes = table.Column<string>(type: "text", nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_quote_revision", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_quote_revision_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_quote_revision_user_SentByUserId",
                        column: x => x.SentByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_quote_signature",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    RevisionNo = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    SignerName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    SignedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IpAddress = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    TermsVersionId = table.Column<int>(type: "integer", nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_quote_signature", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_quote_signature_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_quote_signature_bill_terms_version_TermsVersionId",
                        column: x => x.TermsVersionId,
                        principalTable: "bill_terms_version",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_quote_signature_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_sales_line",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LineId = table.Column<int>(type: "integer", nullable: false),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    SectionId = table.Column<int>(type: "integer", nullable: true),
                    SectionName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Group = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Taxable = table.Column<bool>(type: "boolean", nullable: false),
                    DeliveryId = table.Column<short>(type: "smallint", nullable: true),
                    RequiredProductId = table.Column<int>(type: "integer", nullable: true),
                    StartDays = table.Column<int>(type: "integer", nullable: false),
                    ListPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    TierFromQty = table.Column<int>(type: "integer", nullable: true),
                    IsManualPrice = table.Column<bool>(type: "boolean", nullable: false),
                    Reduction = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_sales_line", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_sales_line_bill_document_line_LineId",
                        column: x => x.LineId,
                        principalTable: "bill_document_line",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "bill_sales_quote",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    RevisionNo = table.Column<int>(type: "integer", nullable: false),
                    PaymentTermId = table.Column<short>(type: "smallint", nullable: false),
                    ShipToAddress = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreditAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SentByUserId = table.Column<int>(type: "integer", nullable: true),
                    EmailedTo = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CloseReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IsWithdrawn = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_sales_quote", x => x.Id);
                    table.CheckConstraint("CK_bill_sales_quote_credit", "\"CreditAmount\" >= 0");
                    table.ForeignKey(
                        name: "FK_bill_sales_quote_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_sales_quote_bill_payment_term_PaymentTermId",
                        column: x => x.PaymentTermId,
                        principalTable: "bill_payment_term",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_sales_quote_user_ClosedByUserId",
                        column: x => x.ClosedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_sales_quote_user_SentByUserId",
                        column: x => x.SentByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "bill_payment_method",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)6, "Account credit" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_order_line_progress_UpdatedByUserId",
                table: "bill_order_line_progress",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_order_line_progress_LineId",
                table: "bill_order_line_progress",
                column: "LineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_revision_SentByUserId",
                table: "bill_quote_revision",
                column: "SentByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_quote_revision_number",
                table: "bill_quote_revision",
                columns: new[] { "DocumentId", "RevisionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_signature_TermsVersionId",
                table: "bill_quote_signature",
                column: "TermsVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_quote_signature_UserId",
                table: "bill_quote_signature",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_quote_signature_DocumentId",
                table: "bill_quote_signature",
                column: "DocumentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_bill_sales_line_LineId",
                table: "bill_sales_line",
                column: "LineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_sales_quote_ClosedByUserId",
                table: "bill_sales_quote",
                column: "ClosedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_sales_quote_PaymentTermId",
                table: "bill_sales_quote",
                column: "PaymentTermId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_sales_quote_SentByUserId",
                table: "bill_sales_quote",
                column: "SentByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_sales_quote_DocumentId",
                table: "bill_sales_quote",
                column: "DocumentId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "bill_payment_method",
                keyColumn: "Id",
                keyValue: (short)6);
        }
    }
}

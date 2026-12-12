using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CreateBillingDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bill_document_context",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_document_context", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bill_document_status",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_document_status", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bill_document_type",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Prefix = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_document_type", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bill_document",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    DocumentTypeId = table.Column<short>(type: "smallint", nullable: false),
                    ContextId = table.Column<short>(type: "smallint", nullable: false),
                    SourceId = table.Column<int>(type: "integer", nullable: true),
                    Number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    BuyerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    BuyerContactUserId = table.Column<int>(type: "integer", nullable: true),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    TaxRate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    Subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CustomerNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    InternalNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_document", x => x.Id);
                    table.CheckConstraint("CK_bill_document_expiry_order", "\"ExpiryDate\" IS NULL OR \"ExpiryDate\" >= \"IssueDate\"");
                    table.CheckConstraint("CK_bill_document_number_not_blank", "char_length(btrim(\"Number\")) > 0");
                    table.CheckConstraint("CK_bill_document_quote_fields", "\"DocumentTypeId\" <> 1 OR (\"ExpiryDate\" IS NOT NULL AND \"BuyerContactUserId\" IS NOT NULL)");
                    table.CheckConstraint("CK_bill_document_tax_rate", "\"TaxRate\" >= 0 AND \"TaxRate\" < 100");
                    table.CheckConstraint("CK_bill_document_totals", "\"Subtotal\" >= 0 AND \"TaxAmount\" >= 0 AND \"Total\" = \"Subtotal\" + \"TaxAmount\"");
                    table.ForeignKey(
                        name: "FK_bill_document_bill_document_context_ContextId",
                        column: x => x.ContextId,
                        principalTable: "bill_document_context",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_bill_document_status_StatusId",
                        column: x => x.StatusId,
                        principalTable: "bill_document_status",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_bill_document_type_DocumentTypeId",
                        column: x => x.DocumentTypeId,
                        principalTable: "bill_document_type",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_company_BuyerCompanyId",
                        column: x => x.BuyerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_user_BuyerContactUserId",
                        column: x => x.BuyerContactUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_document_counter",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    DocumentTypeId = table.Column<short>(type: "smallint", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    LastNumber = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_document_counter", x => x.Id);
                    table.CheckConstraint("CK_bill_document_counter_last", "\"LastNumber\" >= 1");
                    table.ForeignKey(
                        name: "FK_bill_document_counter_bill_document_type_DocumentTypeId",
                        column: x => x.DocumentTypeId,
                        principalTable: "bill_document_type",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_counter_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_document_line",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: true),
                    Sku = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    LineAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_document_line", x => x.Id);
                    table.CheckConstraint("CK_bill_document_line_amount", "\"LineAmount\" = round(\"Quantity\" * \"UnitPrice\", 2)");
                    table.CheckConstraint("CK_bill_document_line_price", "\"UnitPrice\" >= 0");
                    table.CheckConstraint("CK_bill_document_line_quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_bill_document_line_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_bill_document_line_bill_product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "bill_product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "bill_document_context",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)1, "Platform" });

            migrationBuilder.InsertData(
                table: "bill_document_status",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Draft" },
                    { (short)2, "Sent" },
                    { (short)3, "Accepted" },
                    { (short)4, "Declined" }
                });

            migrationBuilder.InsertData(
                table: "bill_document_type",
                columns: new[] { "Id", "Name", "Prefix" },
                values: new object[,]
                {
                    { (short)1, "Quote", "Q" },
                    { (short)2, "Order", "SO" },
                    { (short)3, "Invoice", "INV" },
                    { (short)4, "Payment", "PAY" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_BuyerCompanyId",
                table: "bill_document",
                column: "BuyerCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_BuyerContactUserId",
                table: "bill_document",
                column: "BuyerContactUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_ContextId",
                table: "bill_document",
                column: "ContextId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_CreatedByUserId",
                table: "bill_document",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_DocumentTypeId",
                table: "bill_document",
                column: "DocumentTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_list",
                table: "bill_document",
                columns: new[] { "SellerCompanyId", "DocumentTypeId", "IssueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_StatusId",
                table: "bill_document",
                column: "StatusId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_document_number",
                table: "bill_document",
                columns: new[] { "SellerCompanyId", "DocumentTypeId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_counter_DocumentTypeId",
                table: "bill_document_counter",
                column: "DocumentTypeId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_document_counter_key",
                table: "bill_document_counter",
                columns: new[] { "SellerCompanyId", "DocumentTypeId", "Year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_line_ProductId",
                table: "bill_document_line",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_document_line_position",
                table: "bill_document_line",
                columns: new[] { "DocumentId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_bill_document_type_prefix",
                table: "bill_document_type",
                column: "Prefix",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The model differ filters out drops, so it is written here: children first. Indexes, checks, FKs, the seeded ref rows and the LatestUpdate triggers go with the tables.
            migrationBuilder.DropTable(name: "bill_document_line");
            migrationBuilder.DropTable(name: "bill_document_counter");
            migrationBuilder.DropTable(name: "bill_document");
            migrationBuilder.DropTable(name: "bill_document_type");
            migrationBuilder.DropTable(name: "bill_document_status");
            migrationBuilder.DropTable(name: "bill_document_context");
        }
    }
}

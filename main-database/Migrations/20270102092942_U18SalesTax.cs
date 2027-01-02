using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class U18SalesTax : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "TaxLater",
                table: "bill_document",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "bill_invoice_tax",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    Place = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ChosenState = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    ChosenPlace = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    StateRate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    LocalRate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    StateAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    LocalAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ExcessAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ChoiceId = table.Column<short>(type: "smallint", nullable: false),
                    ReasonId = table.Column<short>(type: "smallint", nullable: false),
                    IsLocalMissing = table.Column<bool>(type: "boolean", nullable: false),
                    IsStateUnknown = table.Column<bool>(type: "boolean", nullable: false),
                    IsStateOff = table.Column<bool>(type: "boolean", nullable: false),
                    IsQuoteSilent = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_invoice_tax", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_invoice_tax_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "bill_tax_acknowledgment",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    TextVersion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Statement = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Changes = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_tax_acknowledgment", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_tax_acknowledgment_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_tax_acknowledgment_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_tax_local_rate",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Place = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    PlaceKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_tax_local_rate", x => x.Id);
                    table.CheckConstraint("CK_bill_tax_local_rate_rate", "\"Rate\" >= 0 AND \"Rate\" <= 25");
                    table.ForeignKey(
                        name: "FK_bill_tax_local_rate_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_tax_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastConfirmedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_tax_settings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_tax_settings_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_tax_state",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    IsOn = table.Column<bool>(type: "boolean", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_tax_state", x => x.Id);
                    table.CheckConstraint("CK_bill_tax_state_rate", "\"Rate\" IS NULL OR (\"Rate\" >= 0 AND \"Rate\" <= 25)");
                    table.ForeignKey(
                        name: "FK_bill_tax_state_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "audit_action_type",
                columns: new[] { "Id", "CategoryId", "Name" },
                values: new object[] { (short)59, (short)2, "Sales tax settings saved" });

            migrationBuilder.InsertData(
                table: "bill_document_event_type",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)10, "Sales tax changed" });

            migrationBuilder.CreateIndex(
                name: "UX_bill_invoice_tax_document",
                table: "bill_invoice_tax",
                column: "DocumentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_tax_acknowledgment_company",
                table: "bill_tax_acknowledgment",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_tax_acknowledgment_UserId",
                table: "bill_tax_acknowledgment",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_tax_local_rate_place",
                table: "bill_tax_local_rate",
                columns: new[] { "CompanyId", "State", "PlaceKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_bill_tax_settings_company",
                table: "bill_tax_settings",
                column: "CompanyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_bill_tax_state_company_code",
                table: "bill_tax_state",
                columns: new[] { "CompanyId", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)59);

            migrationBuilder.DeleteData(
                table: "bill_document_event_type",
                keyColumn: "Id",
                keyValue: (short)10);
        }
    }
}

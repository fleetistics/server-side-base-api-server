using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingDiscounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bill_account_credit",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    BuyerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    VoidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VoidedByUserId = table.Column<int>(type: "integer", nullable: true),
                    VoidReason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_account_credit", x => x.Id);
                    table.CheckConstraint("CK_bill_account_credit_amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_bill_account_credit_company_BuyerCompanyId",
                        column: x => x.BuyerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_account_credit_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_account_credit_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_account_credit_user_VoidedByUserId",
                        column: x => x.VoidedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_promotion_code",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    Value = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    AppliesToId = table.Column<short>(type: "smallint", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    MaxUses = table.Column<int>(type: "integer", nullable: true),
                    OncePerAccount = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_promotion_code", x => x.Id);
                    table.CheckConstraint("CK_bill_promotion_code_dates", "\"EndDate\" >= \"StartDate\"");
                    table.CheckConstraint("CK_bill_promotion_code_uses", "\"MaxUses\" IS NULL OR \"MaxUses\" > 0");
                    table.CheckConstraint("CK_bill_promotion_code_value", "\"Value\" > 0 AND (\"KindId\" <> 1 OR \"Value\" <= 100)");
                    table.ForeignKey(
                        name: "FK_bill_promotion_code_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_promotion_code_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_account_credit_entry",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CreditId = table.Column<int>(type: "integer", nullable: false),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReleasedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_account_credit_entry", x => x.Id);
                    table.CheckConstraint("CK_bill_account_credit_entry_amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_bill_account_credit_entry_bill_account_credit_CreditId",
                        column: x => x.CreditId,
                        principalTable: "bill_account_credit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_account_credit_entry_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_account_credit_entry_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_document_promotion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    PromotionCodeId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_document_promotion", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_document_promotion_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_promotion_bill_promotion_code_PromotionCodeId",
                        column: x => x.PromotionCodeId,
                        principalTable: "bill_promotion_code",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_promotion_code_section",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PromotionCodeId = table.Column<int>(type: "integer", nullable: false),
                    SectionId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_promotion_code_section", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_promotion_code_section_bill_catalog_section_SectionId",
                        column: x => x.SectionId,
                        principalTable: "bill_catalog_section",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_promotion_code_section_bill_promotion_code_PromotionCo~",
                        column: x => x.PromotionCodeId,
                        principalTable: "bill_promotion_code",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bill_account_credit_BuyerCompanyId",
                table: "bill_account_credit",
                column: "BuyerCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_account_credit_CreatedByUserId",
                table: "bill_account_credit",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_account_credit_VoidedByUserId",
                table: "bill_account_credit",
                column: "VoidedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_account_credit_number",
                table: "bill_account_credit",
                columns: new[] { "SellerCompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_account_credit_entry_CreatedByUserId",
                table: "bill_account_credit_entry",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_account_credit_entry_CreditId",
                table: "bill_account_credit_entry",
                column: "CreditId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_account_credit_entry_DocumentId",
                table: "bill_account_credit_entry",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_promotion_PromotionCodeId",
                table: "bill_document_promotion",
                column: "PromotionCodeId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_document_promotion_DocumentId",
                table: "bill_document_promotion",
                column: "DocumentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_promotion_code_CreatedByUserId",
                table: "bill_promotion_code",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_promotion_code_code",
                table: "bill_promotion_code",
                columns: new[] { "SellerCompanyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_promotion_code_section_SectionId",
                table: "bill_promotion_code_section",
                column: "SectionId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_promotion_code_section",
                table: "bill_promotion_code_section",
                columns: new[] { "PromotionCodeId", "SectionId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

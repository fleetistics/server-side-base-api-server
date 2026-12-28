using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bill_terms_version",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SellerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Version = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, collation: "case_insensitive"),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    SourceId = table.Column<short>(type: "smallint", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: true),
                    FileName = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_terms_version", x => x.Id);
                    table.CheckConstraint("CK_bill_terms_version_content", "(\"SourceId\" = 1 AND \"Text\" IS NOT NULL AND \"FileName\" IS NULL) OR (\"SourceId\" = 2 AND \"FileName\" IS NOT NULL AND \"Text\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_bill_terms_version_company_SellerCompanyId",
                        column: x => x.SellerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_terms_version_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bill_document_terms",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DocumentId = table.Column<int>(type: "integer", nullable: false),
                    TermsVersionId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bill_document_terms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bill_document_terms_bill_document_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "bill_document",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bill_document_terms_bill_terms_version_TermsVersionId",
                        column: x => x.TermsVersionId,
                        principalTable: "bill_terms_version",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bill_document_terms_TermsVersionId",
                table: "bill_document_terms",
                column: "TermsVersionId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_document_terms_DocumentId",
                table: "bill_document_terms",
                column: "DocumentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bill_terms_version_CreatedByUserId",
                table: "bill_terms_version",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_bill_terms_version_version",
                table: "bill_terms_version",
                columns: new[] { "SellerCompanyId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

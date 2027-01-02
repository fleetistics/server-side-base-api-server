using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class U17ServicesPackages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "company_service_offer",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ServiceKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OwnerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    IsOffered = table.Column<bool>(type: "boolean", nullable: false),
                    TrialDays = table.Column<int>(type: "integer", nullable: false),
                    PricedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_service_offer", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_service_offer_bill_product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "bill_product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_service_offer_company_OwnerCompanyId",
                        column: x => x.OwnerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_service_package",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    MinLicences = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    ServiceKeys = table.Column<List<string>>(type: "text[]", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_service_package", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_service_package_bill_product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "bill_product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_service_package_company_OwnerCompanyId",
                        column: x => x.OwnerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_account_package",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    PackageId = table.Column<int>(type: "integer", nullable: false),
                    FromDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SetByUserId = table.Column<int>(type: "integer", nullable: false),
                    EndedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedByUserId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_account_package", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_account_package_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_account_package_company_OwnerCompanyId",
                        column: x => x.OwnerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_account_package_company_service_package_PackageId",
                        column: x => x.PackageId,
                        principalTable: "company_service_package",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_account_package_user_EndedByUserId",
                        column: x => x.EndedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_account_package_user_SetByUserId",
                        column: x => x.SetByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_service",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ServiceKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    BasisId = table.Column<short>(type: "smallint", nullable: false),
                    PackageId = table.Column<int>(type: "integer", nullable: true),
                    OrderLineId = table.Column<int>(type: "integer", nullable: true),
                    TrialEndsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    EndedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedByUserId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_service", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_service_bill_document_line_OrderLineId",
                        column: x => x.OrderLineId,
                        principalTable: "bill_document_line",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_service_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_service_company_service_package_PackageId",
                        column: x => x.PackageId,
                        principalTable: "company_service_package",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_service_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_service_user_EndedByUserId",
                        column: x => x.EndedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_service_change",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: true),
                    ServiceKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PackageId = table.Column<int>(type: "integer", nullable: true),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    OldValue = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    NewValue = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_service_change", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_service_change_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_service_change_company_OwnerCompanyId",
                        column: x => x.OwnerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_service_change_company_service_package_PackageId",
                        column: x => x.PackageId,
                        principalTable: "company_service_package",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_company_service_change_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "audit_action_type",
                columns: new[] { "Id", "CategoryId", "Name" },
                values: new object[,]
                {
                    { (short)57, (short)2, "Service pricing changed" },
                    { (short)58, (short)2, "Account services changed" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_company_account_package_CompanyId",
                table: "company_account_package",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_company_account_package_EndedByUserId",
                table: "company_account_package",
                column: "EndedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_company_account_package_OwnerCompanyId_CompanyId",
                table: "company_account_package",
                columns: new[] { "OwnerCompanyId", "CompanyId" },
                unique: true,
                filter: "\"EndedDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_company_account_package_PackageId",
                table: "company_account_package",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_company_account_package_SetByUserId",
                table: "company_account_package",
                column: "SetByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_company_service_CompanyId",
                table: "company_service",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_company_service_CreatedByUserId",
                table: "company_service",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_company_service_EndedByUserId",
                table: "company_service",
                column: "EndedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_company_service_PackageId",
                table: "company_service",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "UX_company_service_open",
                table: "company_service",
                columns: new[] { "CompanyId", "ServiceKey", "BasisId" },
                unique: true,
                filter: "\"EndedDate\" IS NULL AND \"BasisId\" IN (1, 2, 4)");

            migrationBuilder.CreateIndex(
                name: "UX_company_service_order_line",
                table: "company_service",
                column: "OrderLineId",
                unique: true,
                filter: "\"BasisId\" = 3");

            migrationBuilder.CreateIndex(
                name: "IX_company_service_change_CompanyId_ServiceKey_KindId_Creation~",
                table: "company_service_change",
                columns: new[] { "CompanyId", "ServiceKey", "KindId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_company_service_change_OwnerCompanyId",
                table: "company_service_change",
                column: "OwnerCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_company_service_change_PackageId",
                table: "company_service_change",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_company_service_change_UserId",
                table: "company_service_change",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_company_service_offer_OwnerCompanyId",
                table: "company_service_offer",
                column: "OwnerCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_company_service_offer_ProductId",
                table: "company_service_offer",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_company_service_offer_ServiceKey",
                table: "company_service_offer",
                column: "ServiceKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_service_package_OwnerCompanyId_Name",
                table: "company_service_package",
                columns: new[] { "OwnerCompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_service_package_ProductId",
                table: "company_service_package",
                column: "ProductId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)57);

            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)58);
        }
    }
}

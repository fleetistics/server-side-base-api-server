using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CreateSalesManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sales_opportunity_stage",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Probability = table.Column<short>(type: "smallint", nullable: false),
                    IsClosed = table.Column<bool>(type: "boolean", nullable: false),
                    IsWon = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_opportunity_stage", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "sales_pipeline_stage",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    IsOpen = table.Column<bool>(type: "boolean", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_pipeline_stage", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "sales_temperature",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_temperature", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "sales_opportunity",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    StageId = table.Column<short>(type: "smallint", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false, defaultValue: 0m),
                    CloseDate = table.Column<DateOnly>(type: "date", nullable: false),
                    OwnerUserId = table.Column<int>(type: "integer", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_opportunity", x => x.Id);
                    table.CheckConstraint("CK_sales_opportunity_amount", "\"Amount\" >= 0 AND \"Amount\" <= 1000000000.00");
                    table.CheckConstraint("CK_sales_opportunity_closed", "(\"StageId\" IN (4, 5)) = (\"ClosedAt\" IS NOT NULL)");
                    table.CheckConstraint("CK_sales_opportunity_name_not_blank", "char_length(btrim(\"Name\")) > 0");
                    table.ForeignKey(
                        name: "FK_sales_opportunity_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_opportunity_company_OwnerCompanyId",
                        column: x => x.OwnerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_opportunity_sales_opportunity_stage_StageId",
                        column: x => x.StageId,
                        principalTable: "sales_opportunity_stage",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_opportunity_user_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_pipeline_entry",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OwnerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    StageId = table.Column<short>(type: "smallint", nullable: false),
                    TemperatureId = table.Column<short>(type: "smallint", nullable: false),
                    EstimatedValue = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false, defaultValue: 0m),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_pipeline_entry", x => x.Id);
                    table.CheckConstraint("CK_sales_pipeline_entry_value", "\"EstimatedValue\" >= 0 AND \"EstimatedValue\" <= 1000000000.00");
                    table.ForeignKey(
                        name: "FK_sales_pipeline_entry_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_pipeline_entry_company_OwnerCompanyId",
                        column: x => x.OwnerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_pipeline_entry_sales_pipeline_stage_StageId",
                        column: x => x.StageId,
                        principalTable: "sales_pipeline_stage",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_pipeline_entry_sales_temperature_TemperatureId",
                        column: x => x.TemperatureId,
                        principalTable: "sales_temperature",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_opportunity2product",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OpportunityId = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_opportunity2product", x => x.Id);
                    table.ForeignKey(
                        name: "FK_sales_opportunity2product_bill_product_ProductId",
                        column: x => x.ProductId,
                        principalTable: "bill_product",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_sales_opportunity2product_sales_opportunity_OpportunityId",
                        column: x => x.OpportunityId,
                        principalTable: "sales_opportunity",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "sales_opportunity_stage",
                columns: new[] { "Id", "IsClosed", "IsWon", "Name", "Probability" },
                values: new object[,]
                {
                    { (short)1, false, false, "Qualification", (short)20 },
                    { (short)2, false, false, "Proposal", (short)45 },
                    { (short)3, false, false, "Negotiation", (short)70 },
                    { (short)4, true, true, "Closed Won", (short)100 },
                    { (short)5, true, false, "Closed Lost", (short)0 }
                });

            migrationBuilder.InsertData(
                table: "sales_pipeline_stage",
                columns: new[] { "Id", "IsOpen", "Name" },
                values: new object[,]
                {
                    { (short)1, true, "Prospect" },
                    { (short)2, true, "Lead" },
                    { (short)3, false, "Customer" },
                    { (short)4, false, "Inactive" }
                });

            migrationBuilder.InsertData(
                table: "sales_temperature",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Hot" },
                    { (short)2, "Warm" },
                    { (short)3, "Cold" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_sales_opportunity_CompanyId",
                table: "sales_opportunity",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_opportunity_OwnerUserId",
                table: "sales_opportunity",
                column: "OwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_opportunity_stage",
                table: "sales_opportunity",
                columns: new[] { "OwnerCompanyId", "StageId" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_opportunity_StageId",
                table: "sales_opportunity",
                column: "StageId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_opportunity2product_ProductId",
                table: "sales_opportunity2product",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "UX_sales_opportunity2product_pair",
                table: "sales_opportunity2product",
                columns: new[] { "OpportunityId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sales_pipeline_entry_CompanyId",
                table: "sales_pipeline_entry",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_pipeline_entry_stage",
                table: "sales_pipeline_entry",
                columns: new[] { "OwnerCompanyId", "StageId" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_pipeline_entry_StageId",
                table: "sales_pipeline_entry",
                column: "StageId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_pipeline_entry_TemperatureId",
                table: "sales_pipeline_entry",
                column: "TemperatureId");

            migrationBuilder.CreateIndex(
                name: "UX_sales_pipeline_entry_company",
                table: "sales_pipeline_entry",
                columns: new[] { "OwnerCompanyId", "CompanyId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The model differ filters out drops, so it is written here: children first. Indexes, checks, FKs, the seeded ref rows and the LatestUpdate triggers go with the tables.
            migrationBuilder.DropTable(name: "sales_opportunity2product");
            migrationBuilder.DropTable(name: "sales_opportunity");
            migrationBuilder.DropTable(name: "sales_pipeline_entry");
            migrationBuilder.DropTable(name: "sales_opportunity_stage");
            migrationBuilder.DropTable(name: "sales_pipeline_stage");
            migrationBuilder.DropTable(name: "sales_temperature");
        }
    }
}

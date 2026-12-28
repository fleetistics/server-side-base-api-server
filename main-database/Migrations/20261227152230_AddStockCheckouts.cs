using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddStockCheckouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_assembly",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    LocationId = table.Column<int>(type: "integer", nullable: true),
                    OrgUnitId = table.Column<int>(type: "integer", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ArchivedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_assembly", x => x.Id);
                    table.ForeignKey(
                        name: "FK_stock_assembly_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_assembly_org_unit_OrgUnitId",
                        column: x => x.OrgUnitId,
                        principalTable: "org_unit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_stock_assembly_stock_location_LocationId",
                        column: x => x.LocationId,
                        principalTable: "stock_location",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_assembly_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_assembly_part",
                columns: table => new
                {
                    AssemblyId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_assembly_part", x => new { x.AssemblyId, x.ItemId });
                    table.CheckConstraint("CK_stock_assembly_part_Quantity", "\"Quantity\" >= 1");
                    table.ForeignKey(
                        name: "FK_stock_assembly_part_stock_assembly_AssemblyId",
                        column: x => x.AssemblyId,
                        principalTable: "stock_assembly",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_stock_assembly_part_stock_item_ItemId",
                        column: x => x.ItemId,
                        principalTable: "stock_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_checkout",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: true),
                    AssemblyId = table.Column<int>(type: "integer", nullable: true),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    PersonUserId = table.Column<int>(type: "integer", nullable: false),
                    PersonName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OutDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AssetJob = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReturnedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReturnStateId = table.Column<short>(type: "smallint", nullable: true),
                    ReturnedByUserId = table.Column<int>(type: "integer", nullable: true),
                    ReturnRecordedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_checkout", x => x.Id);
                    table.CheckConstraint("CK_stock_checkout_Dates", "\"DueDate\" >= \"OutDate\" AND (\"ReturnedDate\" IS NULL OR \"ReturnedDate\" >= \"OutDate\")");
                    table.CheckConstraint("CK_stock_checkout_Quantity", "\"Quantity\" >= 1");
                    table.CheckConstraint("CK_stock_checkout_Return", "num_nulls(\"ReturnedDate\", \"ReturnStateId\", \"ReturnedByUserId\", \"ReturnRecordedDate\") IN (0, 4)");
                    table.CheckConstraint("CK_stock_checkout_ReturnState", "\"ReturnStateId\" IN (1, 2, 3, 4)");
                    table.CheckConstraint("CK_stock_checkout_Subject", "(\"ItemId\" IS NULL) <> (\"AssemblyId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_stock_checkout_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_checkout_stock_assembly_AssemblyId",
                        column: x => x.AssemblyId,
                        principalTable: "stock_assembly",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_checkout_stock_item_ItemId",
                        column: x => x.ItemId,
                        principalTable: "stock_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_checkout_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_checkout_user_PersonUserId",
                        column: x => x.PersonUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_checkout_user_ReturnedByUserId",
                        column: x => x.ReturnedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_checkout_part",
                columns: table => new
                {
                    CheckoutId = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_checkout_part", x => new { x.CheckoutId, x.ItemId });
                    table.CheckConstraint("CK_stock_checkout_part_Quantity", "\"Quantity\" >= 1");
                    table.ForeignKey(
                        name: "FK_stock_checkout_part_stock_checkout_CheckoutId",
                        column: x => x.CheckoutId,
                        principalTable: "stock_checkout",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_checkout_part_stock_item_ItemId",
                        column: x => x.ItemId,
                        principalTable: "stock_item",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_assembly_CompanyId_Code",
                table: "stock_assembly",
                columns: new[] { "CompanyId", "Code" },
                unique: true,
                filter: "\"ArchivedDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_stock_assembly_CreatedByUserId",
                table: "stock_assembly",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_assembly_LocationId",
                table: "stock_assembly",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_assembly_OrgUnitId",
                table: "stock_assembly",
                column: "OrgUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_assembly_part_ItemId",
                table: "stock_assembly_part",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_AssemblyId",
                table: "stock_checkout",
                column: "AssemblyId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_CompanyId_ReturnedDate_DueDate",
                table: "stock_checkout",
                columns: new[] { "CompanyId", "ReturnedDate", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_CreatedByUserId",
                table: "stock_checkout",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_ItemId",
                table: "stock_checkout",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_PersonUserId",
                table: "stock_checkout",
                column: "PersonUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_ReturnedByUserId",
                table: "stock_checkout",
                column: "ReturnedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_checkout_part_ItemId",
                table: "stock_checkout_part",
                column: "ItemId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

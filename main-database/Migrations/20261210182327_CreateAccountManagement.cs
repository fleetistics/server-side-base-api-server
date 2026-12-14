using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class CreateAccountManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "account_company_account",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    OwnerCompanyId = table.Column<int>(type: "integer", nullable: false),
                    ContactLinkCreated = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account_company_account", x => x.Id);
                    table.CheckConstraint("CK_account_company_account_not_self", "\"OwnerCompanyId\" <> \"CompanyId\"");
                    table.ForeignKey(
                        name: "FK_account_company_account_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_account_company_account_company_OwnerCompanyId",
                        column: x => x.OwnerCompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_account_company_account_CompanyId",
                table: "account_company_account",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "UX_account_company_account_owner_company",
                table: "account_company_account",
                columns: new[] { "OwnerCompanyId", "CompanyId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The model differ filters out drops, so it is written here. Indexes, checks, FKs and the LatestUpdate trigger go with the table.
            migrationBuilder.DropTable(name: "account_company_account");
        }
    }
}

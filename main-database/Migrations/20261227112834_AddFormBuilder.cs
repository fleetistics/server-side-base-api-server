using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddFormBuilder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "company_form",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    LatestNumber = table.Column<int>(type: "integer", nullable: false),
                    PublishedNumber = table.Column<int>(type: "integer", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    UpdatedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DeletedByUserId = table.Column<int>(type: "integer", nullable: true),
                    DeletedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_form", x => x.Id);
                    table.CheckConstraint("CK_company_form_status", "\"StatusId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_company_form_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_form_logo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    FileName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Width = table.Column<int>(type: "integer", nullable: false),
                    Height = table.Column<int>(type: "integer", nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_form_logo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_form_logo_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_form_version",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FormId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    LogoId = table.Column<int>(type: "integer", nullable: true),
                    LogoPosition = table.Column<short>(type: "smallint", nullable: false),
                    LogoSize = table.Column<short>(type: "smallint", nullable: false),
                    PublishedByUserId = table.Column<int>(type: "integer", nullable: true),
                    PublishedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_form_version", x => x.Id);
                    table.CheckConstraint("CK_company_form_version_category", "\"CategoryId\" BETWEEN 1 AND 5");
                    table.CheckConstraint("CK_company_form_version_logo", "\"LogoPosition\" BETWEEN 1 AND 3 AND \"LogoSize\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_company_form_version_company_form_FormId",
                        column: x => x.FormId,
                        principalTable: "company_form",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_company_form_version_company_form_logo_LogoId",
                        column: x => x.LogoId,
                        principalTable: "company_form_logo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_form_field",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    VersionId = table.Column<int>(type: "integer", nullable: false),
                    FieldKey = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    Label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Placeholder = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    HelpText = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IsRequired = table.Column<bool>(type: "boolean", nullable: false),
                    IsHalfWidth = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_form_field", x => x.Id);
                    table.CheckConstraint("CK_company_form_field_type", "\"TypeId\" BETWEEN 1 AND 18");
                    table.ForeignKey(
                        name: "FK_company_form_field_company_form_version_VersionId",
                        column: x => x.VersionId,
                        principalTable: "company_form_version",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "company_form_field_option",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FieldId = table.Column<int>(type: "integer", nullable: false),
                    OptionKey = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_form_field_option", x => x.Id);
                    table.ForeignKey(
                        name: "FK_company_form_field_option_company_form_field_FieldId",
                        column: x => x.FieldId,
                        principalTable: "company_form_field",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_company_form_CompanyId",
                table: "company_form",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_company_form_field_VersionId_FieldKey",
                table: "company_form_field",
                columns: new[] { "VersionId", "FieldKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_form_field_VersionId_Order",
                table: "company_form_field",
                columns: new[] { "VersionId", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_form_field_option_FieldId_OptionKey",
                table: "company_form_field_option",
                columns: new[] { "FieldId", "OptionKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_form_field_option_FieldId_Order",
                table: "company_form_field_option",
                columns: new[] { "FieldId", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_form_logo_CompanyId",
                table: "company_form_logo",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_company_form_logo_FileName",
                table: "company_form_logo",
                column: "FileName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_form_version_FormId_Number",
                table: "company_form_version",
                columns: new[] { "FormId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_company_form_version_LogoId",
                table: "company_form_version",
                column: "LogoId");

            migrationBuilder.CreateIndex(
                name: "UX_company_form_version_draft",
                table: "company_form_version",
                column: "FormId",
                unique: true,
                filter: "\"PublishedDate\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

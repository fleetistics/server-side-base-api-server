using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fleet_incident",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    Summary = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    IncidentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    IncidentTime = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    SeverityId = table.Column<short>(type: "smallint", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    Location = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Description = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    CompanyAssetId = table.Column<int>(type: "integer", nullable: true),
                    DriverUserId = table.Column<int>(type: "integer", nullable: true),
                    ReportedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Witnesses = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    HasThirdParty = table.Column<bool>(type: "boolean", nullable: false),
                    ThirdPartyName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ThirdPartyPhone = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ThirdPartyInsurance = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    HasInjuries = table.Column<bool>(type: "boolean", nullable: false),
                    InjuryDetails = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    HasAuthorityReport = table.Column<bool>(type: "boolean", nullable: false),
                    AuthorityReportNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_incident", x => x.Id);
                    table.CheckConstraint("CK_fleet_incident_severity", "\"SeverityId\" BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_fleet_incident_status", "\"StatusId\" BETWEEN 1 AND 6");
                    table.CheckConstraint("CK_fleet_incident_type", "\"TypeId\" BETWEEN 1 AND 9");
                    table.ForeignKey(
                        name: "FK_fleet_incident_asset_company_asset_CompanyAssetId",
                        column: x => x.CompanyAssetId,
                        principalTable: "asset_company_asset",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_incident_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_incident_user_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_incident_user_DriverUserId",
                        column: x => x.DriverUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_incident_counter",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    LastNumber = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_incident_counter", x => new { x.CompanyId, x.Year });
                    table.ForeignKey(
                        name: "FK_fleet_incident_counter_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_incident_department",
                columns: table => new
                {
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    DepartmentId = table.Column<short>(type: "smallint", nullable: false),
                    ContactName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_incident_department", x => new { x.CompanyId, x.DepartmentId });
                    table.CheckConstraint("CK_fleet_incident_department_id", "\"DepartmentId\" BETWEEN 1 AND 7");
                    table.ForeignKey(
                        name: "FK_fleet_incident_department_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_incident_change",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IncidentId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FromId = table.Column<short>(type: "smallint", nullable: true),
                    ToId = table.Column<short>(type: "smallint", nullable: true),
                    ChangedByUserId = table.Column<int>(type: "integer", nullable: false),
                    ChangedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_incident_change", x => x.Id);
                    table.CheckConstraint("CK_fleet_incident_change_kind", "\"KindId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_fleet_incident_change_fleet_incident_IncidentId",
                        column: x => x.IncidentId,
                        principalTable: "fleet_incident",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_incident_change_user_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_incident_file",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IncidentId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    FileName = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    OriginalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_incident_file", x => x.Id);
                    table.CheckConstraint("CK_fleet_incident_file_kind", "\"KindId\" BETWEEN 1 AND 3");
                    table.ForeignKey(
                        name: "FK_fleet_incident_file_fleet_incident_IncidentId",
                        column: x => x.IncidentId,
                        principalTable: "fleet_incident",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_incident_file_user_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fleet_incident_share",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IncidentId = table.Column<int>(type: "integer", nullable: false),
                    DepartmentId = table.Column<short>(type: "smallint", nullable: false),
                    ContactName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SharedByUserId = table.Column<int>(type: "integer", nullable: false),
                    SharedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    Problem = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EmailRef = table.Column<Guid>(type: "uuid", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fleet_incident_share", x => x.Id);
                    table.CheckConstraint("CK_fleet_incident_share_department", "\"DepartmentId\" BETWEEN 1 AND 7");
                    table.CheckConstraint("CK_fleet_incident_share_status", "\"StatusId\" BETWEEN 1 AND 4");
                    table.ForeignKey(
                        name: "FK_fleet_incident_share_fleet_incident_IncidentId",
                        column: x => x.IncidentId,
                        principalTable: "fleet_incident",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_fleet_incident_share_user_SharedByUserId",
                        column: x => x.SharedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_CompanyAssetId",
                table: "fleet_incident",
                column: "CompanyAssetId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_CompanyId_Code",
                table: "fleet_incident",
                columns: new[] { "CompanyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_CompanyId_IncidentDate",
                table: "fleet_incident",
                columns: new[] { "CompanyId", "IncidentDate" });

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_CreatedByUserId",
                table: "fleet_incident",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_DriverUserId",
                table: "fleet_incident",
                column: "DriverUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_change_ChangedByUserId",
                table: "fleet_incident_change",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_change_IncidentId",
                table: "fleet_incident_change",
                column: "IncidentId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_file_FileName",
                table: "fleet_incident_file",
                column: "FileName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_file_IncidentId",
                table: "fleet_incident_file",
                column: "IncidentId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_file_UploadedByUserId",
                table: "fleet_incident_file",
                column: "UploadedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_share_EmailRef",
                table: "fleet_incident_share",
                column: "EmailRef",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_share_IncidentId",
                table: "fleet_incident_share",
                column: "IncidentId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_share_SharedByUserId",
                table: "fleet_incident_share",
                column: "SharedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_fleet_incident_share_unfinished",
                table: "fleet_incident_share",
                column: "IncidentId",
                filter: "\"StatusId\" IN (1, 2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

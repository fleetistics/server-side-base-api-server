using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class MapIcons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "map_icon_category",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Key = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SortOrder = table.Column<short>(type: "smallint", nullable: false),
                    IconSize = table.Column<short>(type: "smallint", nullable: true),
                    AnchorX = table.Column<double>(type: "double precision", nullable: true),
                    AnchorY = table.Column<double>(type: "double precision", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon_category", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "map_icon_change_action",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon_change_action", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "map_icon_color",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Key = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Hex = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    SortOrder = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon_color", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "map_icon_config_version",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon_config_version", x => x.Id);
                    table.ForeignKey(
                        name: "FK_map_icon_config_version_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "map_icon_status",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon_status", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "map_icon_kind",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    Key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon_kind", x => x.Id);
                    table.UniqueConstraint("AK_map_icon_kind_id_category", x => new { x.Id, x.CategoryId });
                    table.ForeignKey(
                        name: "FK_map_icon_kind_map_icon_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "map_icon_category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "map_icon_state",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    Key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<short>(type: "smallint", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon_state", x => x.Id);
                    table.UniqueConstraint("AK_map_icon_state_id_category", x => new { x.Id, x.CategoryId });
                    table.ForeignKey(
                        name: "FK_map_icon_state_map_icon_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "map_icon_category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "map_icon",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    Tags = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EditedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon", x => x.Id);
                    table.ForeignKey(
                        name: "FK_map_icon_map_icon_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "map_icon_category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_map_icon_status_StatusId",
                        column: x => x.StatusId,
                        principalTable: "map_icon_status",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "map_icon_assignment",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CompanyId = table.Column<int>(type: "integer", nullable: true),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: true),
                    StateId = table.Column<short>(type: "smallint", nullable: true),
                    IconId = table.Column<int>(type: "integer", nullable: false),
                    ColorId = table.Column<short>(type: "smallint", nullable: false),
                    ParamsJson = table.Column<string>(type: "jsonb", nullable: true),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon_assignment", x => x.Id);
                    table.ForeignKey(
                        name: "FK_map_icon_assignment_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_map_icon_assignment_map_icon_IconId",
                        column: x => x.IconId,
                        principalTable: "map_icon",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_assignment_map_icon_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "map_icon_category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_assignment_map_icon_color_ColorId",
                        column: x => x.ColorId,
                        principalTable: "map_icon_color",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_assignment_map_icon_kind_KindId_CategoryId",
                        columns: x => new { x.KindId, x.CategoryId },
                        principalTable: "map_icon_kind",
                        principalColumns: new[] { "Id", "CategoryId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_assignment_map_icon_state_StateId_CategoryId",
                        columns: x => new { x.StateId, x.CategoryId },
                        principalTable: "map_icon_state",
                        principalColumns: new[] { "Id", "CategoryId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_assignment_user_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "map_icon_change_log",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: true),
                    CompanyId = table.Column<int>(type: "integer", nullable: true),
                    ActionId = table.Column<short>(type: "smallint", nullable: false),
                    IconId = table.Column<int>(type: "integer", nullable: true),
                    ColorId = table.Column<short>(type: "smallint", nullable: true),
                    AssignmentId = table.Column<int>(type: "integer", nullable: true),
                    Details = table.Column<string>(type: "jsonb", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon_change_log", x => x.Id);
                    table.ForeignKey(
                        name: "FK_map_icon_change_log_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_change_log_map_icon_IconId",
                        column: x => x.IconId,
                        principalTable: "map_icon",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_change_log_map_icon_change_action_ActionId",
                        column: x => x.ActionId,
                        principalTable: "map_icon_change_action",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_change_log_map_icon_color_ColorId",
                        column: x => x.ColorId,
                        principalTable: "map_icon_color",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_change_log_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "map_icon_file",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IconId = table.Column<int>(type: "integer", nullable: false),
                    ColorId = table.Column<short>(type: "smallint", nullable: false),
                    FileKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    OriginalFileName = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                    PreviewKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    UploadDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UploadedByUserId = table.Column<int>(type: "integer", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_map_icon_file", x => x.Id);
                    table.ForeignKey(
                        name: "FK_map_icon_file_map_icon_IconId",
                        column: x => x.IconId,
                        principalTable: "map_icon",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_map_icon_file_map_icon_color_ColorId",
                        column: x => x.ColorId,
                        principalTable: "map_icon_color",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_map_icon_file_user_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "map_icon_category",
                columns: new[] { "Id", "AnchorX", "AnchorY", "IconSize", "Key", "Name", "SortOrder" },
                values: new object[,]
                {
                    { (short)1, 0.5, 0.5, (short)32, "assets", "Assets", (short)2 },
                    { (short)2, 0.5, 0.5, (short)24, "asset_alert", "Alerts", (short)3 },
                    { (short)3, 0.5, 0.5, (short)32, "weather", "Weather", (short)1 },
                    { (short)4, null, null, null, "road", "Road, HOS & other", (short)4 },
                    { (short)5, null, null, null, "controls", "Map controls & app", (short)5 }
                });

            migrationBuilder.InsertData(
                table: "map_icon_change_action",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Import pack" },
                    { (short)2, "Icon created" },
                    { (short)3, "Renamed" },
                    { (short)4, "Tags changed" },
                    { (short)5, "Moved to another category" },
                    { (short)6, "Hidden" },
                    { (short)7, "Shown again" },
                    { (short)8, "File replaced" },
                    { (short)9, "Assignment set" },
                    { (short)10, "Assignment reset to default" }
                });

            migrationBuilder.InsertData(
                table: "map_icon_color",
                columns: new[] { "Id", "Hex", "Key", "Name", "SortOrder" },
                values: new object[,]
                {
                    { (short)1, "#1565c0", "blue", "Blue", (short)1 },
                    { (short)2, "#ef7d00", "orange", "Orange", (short)2 },
                    { (short)3, "#d32f2f", "red", "Red", (short)3 },
                    { (short)4, "#111111", "black", "Black", (short)4 }
                });

            migrationBuilder.InsertData(
                table: "map_icon_status",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Active" },
                    { (short)2, "Hidden" }
                });

            migrationBuilder.InsertData(
                table: "map_icon_kind",
                columns: new[] { "Id", "CategoryId", "Key", "Name", "SortOrder" },
                values: new object[,]
                {
                    { (short)1, (short)1, "phone", "Phone", (short)1 },
                    { (short)2, (short)1, "car", "Car", (short)2 },
                    { (short)3, (short)1, "pickup", "Pickup", (short)3 },
                    { (short)4, (short)1, "truck", "Truck", (short)4 },
                    { (short)5, (short)1, "van", "Van", (short)5 },
                    { (short)6, (short)1, "bus", "Bus", (short)6 },
                    { (short)7, (short)1, "motorcycle", "Motorcycle", (short)7 },
                    { (short)8, (short)1, "trailer", "Trailer", (short)8 },
                    { (short)9, (short)1, "equipment", "Equipment", (short)9 },
                    { (short)10, (short)1, "other", "Other", (short)10 },
                    { (short)101, (short)2, "low_battery", "Low battery", (short)1 },
                    { (short)102, (short)2, "engine_fault", "Engine fault", (short)2 }
                });

            migrationBuilder.InsertData(
                table: "map_icon_state",
                columns: new[] { "Id", "CategoryId", "Key", "Name", "SortOrder" },
                values: new object[,]
                {
                    { (short)1, (short)1, "moving", "Moving", (short)1 },
                    { (short)2, (short)1, "idle", "Idle", (short)2 },
                    { (short)3, (short)1, "parked", "Parked", (short)3 },
                    { (short)4, (short)1, "offline", "Offline", (short)4 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_CategoryId_Name",
                table: "map_icon",
                columns: new[] { "CategoryId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_StatusId",
                table: "map_icon",
                column: "StatusId");

            migrationBuilder.CreateIndex(
                name: "UX_map_icon_code",
                table: "map_icon",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_assignment_CategoryId",
                table: "map_icon_assignment",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_assignment_ColorId",
                table: "map_icon_assignment",
                column: "ColorId");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_assignment_CompanyId",
                table: "map_icon_assignment",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_assignment_IconId",
                table: "map_icon_assignment",
                column: "IconId");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_assignment_KindId_CategoryId",
                table: "map_icon_assignment",
                columns: new[] { "KindId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_assignment_StateId_CategoryId",
                table: "map_icon_assignment",
                columns: new[] { "StateId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_assignment_UpdatedByUserId",
                table: "map_icon_assignment",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_map_icon_category_key",
                table: "map_icon_category",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_change_log_ActionId",
                table: "map_icon_change_log",
                column: "ActionId");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_change_log_ColorId",
                table: "map_icon_change_log",
                column: "ColorId");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_change_log_CompanyId_CreationDate",
                table: "map_icon_change_log",
                columns: new[] { "CompanyId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_change_log_CreationDate",
                table: "map_icon_change_log",
                column: "CreationDate");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_change_log_IconId",
                table: "map_icon_change_log",
                column: "IconId");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_change_log_UserId",
                table: "map_icon_change_log",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "UX_map_icon_color_key",
                table: "map_icon_color",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_config_version_CompanyId",
                table: "map_icon_config_version",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_file_ColorId",
                table: "map_icon_file",
                column: "ColorId");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_file_FileKey",
                table: "map_icon_file",
                column: "FileKey");

            migrationBuilder.CreateIndex(
                name: "IX_map_icon_file_UploadedByUserId",
                table: "map_icon_file",
                column: "UploadedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_map_icon_file_icon_color",
                table: "map_icon_file",
                columns: new[] { "IconId", "ColorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_map_icon_kind_category_key",
                table: "map_icon_kind",
                columns: new[] { "CategoryId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_map_icon_state_category_key",
                table: "map_icon_state",
                columns: new[] { "CategoryId", "Key" },
                unique: true);

            // Two unique indexes EF cannot model because they are on an expression, so they are written by hand (the model says so too).
            // A null company, kind or state counts as a value of its own (as 0: ids start at 1), so there is exactly one platform default per
            // (category, kind, state), and at most one version row per company and one for the platform. COALESCE works on every PostgreSQL
            // version, where NULLS NOT DISTINCT would need 15 or later.
            migrationBuilder.Sql("CREATE UNIQUE INDEX \"UX_map_icon_assignment_slot\" ON map_icon_assignment (COALESCE(\"CompanyId\", 0), \"CategoryId\", COALESCE(\"KindId\", 0), COALESCE(\"StateId\", 0));");
            migrationBuilder.Sql("CREATE UNIQUE INDEX \"UX_map_icon_config_version_company\" ON map_icon_config_version (COALESCE(\"CompanyId\", 0));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

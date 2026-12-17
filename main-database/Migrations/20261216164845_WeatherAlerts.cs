using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class WeatherAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "weather_alert_area_source",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_area_source", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_category",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_category", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_certainty",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_certainty", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_device_left_reason",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_device_left_reason", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_end_reason",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_end_reason", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_event_kind_status",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_event_kind_status", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_feed_state",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Job = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    LastAttemptDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastSuccessDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConsecutiveFailures = table.Column<int>(type: "integer", nullable: false),
                    LastError = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_feed_state", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_inbox_source",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_inbox_source", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_level",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_level", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_message_type",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_message_type", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_provider",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_provider", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_response",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_response", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_seen_file",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    SeenDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_seen_file", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_severity",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Color = table.Column<string>(type: "text", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_severity", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_status",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_status", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_urgency",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_urgency", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_zone_kind",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_zone_kind", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_event_kind",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ToolTip = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)1),
                    MapIconKindId = table.Column<short>(type: "smallint", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_event_kind", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weather_alert_event_kind_weather_alert_event_kind_status_St~",
                        column: x => x.StatusId,
                        principalTable: "weather_alert_event_kind_status",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_inbox",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReceivedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    Body = table.Column<string>(type: "text", nullable: false),
                    SourceId = table.Column<short>(type: "smallint", nullable: false),
                    ProcessedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_inbox", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weather_alert_inbox_weather_alert_inbox_source_SourceId",
                        column: x => x.SourceId,
                        principalTable: "weather_alert_inbox_source",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_zone",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Area = table.Column<MultiPolygon>(type: "geometry (MultiPolygon, 4326)", nullable: true),
                    AreaSimplified = table.Column<MultiPolygon>(type: "geometry (MultiPolygon, 4326)", nullable: true),
                    BboxMinLongitude = table.Column<double>(type: "double precision", nullable: true),
                    BboxMinLatitude = table.Column<double>(type: "double precision", nullable: true),
                    BboxMaxLongitude = table.Column<double>(type: "double precision", nullable: true),
                    BboxMaxLatitude = table.Column<double>(type: "double precision", nullable: true),
                    FetchedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_zone", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weather_alert_zone_weather_alert_zone_kind_KindId",
                        column: x => x.KindId,
                        principalTable: "weather_alert_zone_kind",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_event_type",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProviderId = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false, collation: "case_insensitive"),
                    EventKindId = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)23),
                    DefaultLevelId = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)6),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_event_type", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weather_alert_event_type_weather_alert_event_kind_EventKind~",
                        column: x => x.EventKindId,
                        principalTable: "weather_alert_event_kind",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_event_type_weather_alert_level_DefaultLevelId",
                        column: x => x.DefaultLevelId,
                        principalTable: "weather_alert_level",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_event_type_weather_alert_provider_ProviderId",
                        column: x => x.ProviderId,
                        principalTable: "weather_alert_provider",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProviderId = table.Column<short>(type: "smallint", nullable: false),
                    FirstProviderMessageId = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    CurrentProviderMessageId = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    EventTypeId = table.Column<int>(type: "integer", nullable: false),
                    EventKindId = table.Column<short>(type: "smallint", nullable: false),
                    LevelId = table.Column<short>(type: "smallint", nullable: false),
                    SeverityId = table.Column<short>(type: "smallint", nullable: false),
                    UrgencyId = table.Column<short>(type: "smallint", nullable: false),
                    CertaintyId = table.Column<short>(type: "smallint", nullable: false),
                    CategoryId = table.Column<short>(type: "smallint", nullable: false),
                    ResponseId = table.Column<short>(type: "smallint", nullable: true),
                    StatusId = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)1),
                    IsMarine = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    ProviderColour = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Headline = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Description = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: true),
                    Instructions = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    HeadlineFr = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    DescriptionFr = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: true),
                    InstructionsFr = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    AreaDescription = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    FirstSentDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastSentDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EffectiveDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OnsetDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ExpirationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndReasonId = table.Column<short>(type: "smallint", nullable: true),
                    AreaSourceId = table.Column<short>(type: "smallint", nullable: true),
                    Area = table.Column<MultiPolygon>(type: "geometry (MultiPolygon, 4326)", nullable: true),
                    AreaSimplified = table.Column<MultiPolygon>(type: "geometry (MultiPolygon, 4326)", nullable: true),
                    IconPoint = table.Column<Point>(type: "geometry (Point, 4326)", nullable: true),
                    BboxMinLongitude = table.Column<double>(type: "double precision", nullable: true),
                    BboxMinLatitude = table.Column<double>(type: "double precision", nullable: true),
                    BboxMaxLongitude = table.Column<double>(type: "double precision", nullable: true),
                    BboxMaxLatitude = table.Column<double>(type: "double precision", nullable: true),
                    ZoneCodes = table.Column<string[]>(type: "text[]", nullable: false),
                    AreaVersion = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_area_source_AreaSourceId",
                        column: x => x.AreaSourceId,
                        principalTable: "weather_alert_area_source",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "weather_alert_category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_certainty_CertaintyId",
                        column: x => x.CertaintyId,
                        principalTable: "weather_alert_certainty",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_end_reason_EndReasonId",
                        column: x => x.EndReasonId,
                        principalTable: "weather_alert_end_reason",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_event_kind_EventKindId",
                        column: x => x.EventKindId,
                        principalTable: "weather_alert_event_kind",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_event_type_EventTypeId",
                        column: x => x.EventTypeId,
                        principalTable: "weather_alert_event_type",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_level_LevelId",
                        column: x => x.LevelId,
                        principalTable: "weather_alert_level",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_provider_ProviderId",
                        column: x => x.ProviderId,
                        principalTable: "weather_alert_provider",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_response_ResponseId",
                        column: x => x.ResponseId,
                        principalTable: "weather_alert_response",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_severity_SeverityId",
                        column: x => x.SeverityId,
                        principalTable: "weather_alert_severity",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_status_StatusId",
                        column: x => x.StatusId,
                        principalTable: "weather_alert_status",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_weather_alert_urgency_UrgencyId",
                        column: x => x.UrgencyId,
                        principalTable: "weather_alert_urgency",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_area_part",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WeatherAlertId = table.Column<int>(type: "integer", nullable: false),
                    Part = table.Column<Geometry>(type: "geometry (Geometry, 4326)", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_area_part", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weather_alert_area_part_weather_alert_WeatherAlertId",
                        column: x => x.WeatherAlertId,
                        principalTable: "weather_alert",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_device",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WeatherAlertId = table.Column<int>(type: "integer", nullable: false),
                    GpsDeviceId = table.Column<int>(type: "integer", nullable: false),
                    CompanyId = table.Column<int>(type: "integer", nullable: false),
                    EnteredDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LeftDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EnteredLocation = table.Column<Point>(type: "geometry (Point, 4326)", nullable: false),
                    LastSeenInsideDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AreaVersion = table.Column<int>(type: "integer", nullable: false),
                    LeftReasonId = table.Column<short>(type: "smallint", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_device", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weather_alert_device_company_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "company",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_device_gps_device_GpsDeviceId",
                        column: x => x.GpsDeviceId,
                        principalTable: "gps_device",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_device_weather_alert_WeatherAlertId",
                        column: x => x.WeatherAlertId,
                        principalTable: "weather_alert",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_weather_alert_device_weather_alert_device_left_reason_LeftR~",
                        column: x => x.LeftReasonId,
                        principalTable: "weather_alert_device_left_reason",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "weather_alert_message",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProviderId = table.Column<short>(type: "smallint", nullable: false),
                    ProviderMessageId = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    WeatherAlertId = table.Column<int>(type: "integer", nullable: true),
                    MessageTypeId = table.Column<short>(type: "smallint", nullable: false),
                    StatusId = table.Column<short>(type: "smallint", nullable: false),
                    SentDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    References = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    Payload = table.Column<string>(type: "text", nullable: false),
                    ReceivedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_weather_alert_message", x => x.Id);
                    table.ForeignKey(
                        name: "FK_weather_alert_message_weather_alert_WeatherAlertId",
                        column: x => x.WeatherAlertId,
                        principalTable: "weather_alert",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_weather_alert_message_weather_alert_message_type_MessageTyp~",
                        column: x => x.MessageTypeId,
                        principalTable: "weather_alert_message_type",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_message_weather_alert_provider_ProviderId",
                        column: x => x.ProviderId,
                        principalTable: "weather_alert_provider",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_weather_alert_message_weather_alert_status_StatusId",
                        column: x => x.StatusId,
                        principalTable: "weather_alert_status",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "weather_alert_area_source",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Polygons" },
                    { (short)2, "Zones" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_category",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Geo" },
                    { (short)2, "Met" },
                    { (short)3, "Safety" },
                    { (short)4, "Security" },
                    { (short)5, "Rescue" },
                    { (short)6, "Fire" },
                    { (short)7, "Health" },
                    { (short)8, "Env" },
                    { (short)9, "Transport" },
                    { (short)10, "Infra" },
                    { (short)11, "CBRNE" },
                    { (short)12, "Other" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_certainty",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Observed" },
                    { (short)2, "Likely" },
                    { (short)3, "Possible" },
                    { (short)4, "Unlikely" },
                    { (short)5, "Unknown" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_device_left_reason",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "DroveOut" },
                    { (short)2, "AlertEnded" },
                    { (short)3, "AreaChanged" },
                    { (short)4, "Hidden" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_end_reason",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Expired" },
                    { (short)2, "Cancelled" },
                    { (short)3, "Vanished" },
                    { (short)4, "Ended" },
                    { (short)5, "Replaced" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_event_kind_status",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Active" },
                    { (short)2, "Archived" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_inbox_source",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Relay" },
                    { (short)2, "Direct" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_level",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Emergency" },
                    { (short)2, "Warning" },
                    { (short)3, "Watch" },
                    { (short)4, "Advisory" },
                    { (short)5, "Statement" },
                    { (short)6, "Other" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_message_type",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Alert" },
                    { (short)2, "Update" },
                    { (short)3, "Cancel" },
                    { (short)4, "Ack" },
                    { (short)5, "Error" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_provider",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "NWS" },
                    { (short)2, "FEMA (IPAWS)" },
                    { (short)3, "OpenWeather" },
                    { (short)4, "ECCC" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_response",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Shelter" },
                    { (short)2, "Evacuate" },
                    { (short)3, "Prepare" },
                    { (short)4, "Execute" },
                    { (short)5, "Avoid" },
                    { (short)6, "Monitor" },
                    { (short)7, "Assess" },
                    { (short)8, "AllClear" },
                    { (short)9, "None" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_severity",
                columns: new[] { "Id", "Color", "Name" },
                values: new object[,]
                {
                    { (short)1, "#D50000", "Extreme" },
                    { (short)2, "#FF6D00", "Severe" },
                    { (short)3, "#FFC400", "Moderate" },
                    { (short)4, "#00B0FF", "Minor" },
                    { (short)5, "#9E9E9E", "Unknown" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_status",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Actual" },
                    { (short)2, "Exercise" },
                    { (short)3, "System" },
                    { (short)4, "Test" },
                    { (short)5, "Draft" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_urgency",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Immediate" },
                    { (short)2, "Expected" },
                    { (short)3, "Future" },
                    { (short)4, "Past" },
                    { (short)5, "Unknown" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_zone_kind",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "county" },
                    { (short)2, "forecast" },
                    { (short)3, "fire" },
                    { (short)4, "marine" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_event_kind",
                columns: new[] { "Id", "MapIconKindId", "Name", "StatusId", "ToolTip" },
                values: new object[,]
                {
                    { (short)1, null, "Tornado", (short)1, "Tornado warnings and watches" },
                    { (short)2, null, "Severe Thunderstorm", (short)1, "Severe thunderstorms: hail, damaging wind" },
                    { (short)3, null, "Lightning", (short)1, "Lightning" },
                    { (short)4, null, "Rain", (short)1, "Heavy rain" },
                    { (short)5, null, "Flood", (short)1, "Flash, river, coastal and lakeshore flooding" },
                    { (short)6, null, "Winter Storm / Snow & Ice", (short)1, "Snow, blizzard, ice storm, freezing rain, snow squall" },
                    { (short)7, null, "Freeze / Frost", (short)1, "Freeze and frost" },
                    { (short)8, null, "Cold", (short)1, "Extreme cold" },
                    { (short)9, null, "Heat", (short)1, "Extreme heat" },
                    { (short)10, null, "Wind", (short)1, "High wind" },
                    { (short)11, null, "Fog", (short)1, "Dense and freezing fog" },
                    { (short)12, null, "Dust", (short)1, "Blowing dust, dust storms, ashfall" },
                    { (short)13, null, "Smoke / Air Quality", (short)1, "Smoke, air quality and air stagnation" },
                    { (short)14, null, "Fire", (short)1, "Fire weather and fires" },
                    { (short)15, null, "Hurricane / Tropical", (short)1, "Hurricanes, typhoons and tropical storms" },
                    { (short)16, null, "Storm Surge", (short)1, "Storm surge" },
                    { (short)17, null, "Tsunami", (short)1, "Tsunami" },
                    { (short)18, null, "High Surf / Rip Current", (short)1, "High surf, rip currents, beach hazards" },
                    { (short)19, null, "Marine", (short)1, "Marine products: gale, storm, small craft, hazardous seas" },
                    { (short)20, null, "Avalanche", (short)1, "Avalanche" },
                    { (short)21, null, "Civil Emergency", (short)1, "Civil emergencies, evacuations, missing children, hazardous materials" },
                    { (short)22, null, "Test", (short)1, "Test messages" },
                    { (short)23, null, "General", (short)1, "Everything not mapped to a hazard yet" }
                });

            migrationBuilder.InsertData(
                table: "weather_alert_event_type",
                columns: new[] { "Id", "DefaultLevelId", "EventKindId", "Name", "ProviderId" },
                values: new object[,]
                {
                    { 1, (short)6, (short)21, "911 Telephone Outage", (short)1 },
                    { 2, (short)6, (short)21, "Administrative Message", (short)1 },
                    { 3, (short)6, (short)13, "Air Quality Alert", (short)1 },
                    { 4, (short)4, (short)13, "Air Stagnation Advisory", (short)1 },
                    { 5, (short)4, (short)12, "Ashfall Advisory", (short)1 },
                    { 6, (short)2, (short)12, "Ashfall Warning", (short)1 },
                    { 7, (short)4, (short)20, "Avalanche Advisory", (short)1 },
                    { 8, (short)2, (short)20, "Avalanche Warning", (short)1 },
                    { 9, (short)3, (short)20, "Avalanche Watch", (short)1 },
                    { 10, (short)5, (short)18, "Beach Hazards Statement", (short)1 },
                    { 11, (short)2, (short)6, "Blizzard Warning", (short)1 },
                    { 12, (short)4, (short)12, "Blowing Dust Advisory", (short)1 },
                    { 13, (short)2, (short)12, "Blowing Dust Warning", (short)1 },
                    { 14, (short)6, (short)21, "Blue Alert", (short)1 },
                    { 15, (short)4, (short)10, "Brisk Wind Advisory", (short)1 },
                    { 16, (short)1, (short)21, "Child Abduction Emergency", (short)1 },
                    { 17, (short)2, (short)21, "Civil Danger Warning", (short)1 },
                    { 18, (short)6, (short)21, "Civil Emergency Message", (short)1 },
                    { 19, (short)4, (short)5, "Coastal Flood Advisory", (short)1 },
                    { 20, (short)5, (short)5, "Coastal Flood Statement", (short)1 },
                    { 21, (short)2, (short)5, "Coastal Flood Warning", (short)1 },
                    { 22, (short)3, (short)5, "Coastal Flood Watch", (short)1 },
                    { 23, (short)4, (short)8, "Cold Weather Advisory", (short)1 },
                    { 24, (short)4, (short)11, "Dense Fog Advisory", (short)1 },
                    { 25, (short)4, (short)13, "Dense Smoke Advisory", (short)1 },
                    { 26, (short)4, (short)12, "Dust Advisory", (short)1 },
                    { 27, (short)2, (short)12, "Dust Storm Warning", (short)1 },
                    { 28, (short)2, (short)21, "Earthquake Warning", (short)1 },
                    { 29, (short)6, (short)21, "Evacuation Immediate", (short)1 },
                    { 30, (short)2, (short)9, "Extreme Heat Warning", (short)1 },
                    { 31, (short)3, (short)9, "Extreme Heat Watch", (short)1 },
                    { 32, (short)2, (short)8, "Extreme Cold Warning", (short)1 },
                    { 33, (short)3, (short)8, "Extreme Cold Watch", (short)1 },
                    { 34, (short)6, (short)14, "Extreme Fire Danger", (short)1 },
                    { 35, (short)2, (short)10, "Extreme Wind Warning", (short)1 },
                    { 36, (short)2, (short)14, "Fire Warning", (short)1 },
                    { 37, (short)3, (short)14, "Fire Weather Watch", (short)1 },
                    { 38, (short)5, (short)5, "Flash Flood Statement", (short)1 },
                    { 39, (short)2, (short)5, "Flash Flood Warning", (short)1 },
                    { 40, (short)3, (short)5, "Flash Flood Watch", (short)1 },
                    { 41, (short)4, (short)5, "Flood Advisory", (short)1 },
                    { 42, (short)5, (short)5, "Flood Statement", (short)1 },
                    { 43, (short)2, (short)5, "Flood Warning", (short)1 },
                    { 44, (short)3, (short)5, "Flood Watch", (short)1 },
                    { 45, (short)2, (short)7, "Freeze Warning", (short)1 },
                    { 46, (short)3, (short)7, "Freeze Watch", (short)1 },
                    { 47, (short)4, (short)11, "Freezing Fog Advisory", (short)1 },
                    { 48, (short)4, (short)19, "Freezing Spray Advisory", (short)1 },
                    { 49, (short)4, (short)7, "Frost Advisory", (short)1 },
                    { 50, (short)2, (short)19, "Gale Warning", (short)1 },
                    { 51, (short)3, (short)19, "Gale Watch", (short)1 },
                    { 52, (short)2, (short)21, "Hazardous Materials Warning", (short)1 },
                    { 53, (short)2, (short)19, "Hazardous Seas Warning", (short)1 },
                    { 54, (short)3, (short)19, "Hazardous Seas Watch", (short)1 },
                    { 55, (short)6, (short)23, "Hazardous Weather Outlook", (short)1 },
                    { 56, (short)4, (short)9, "Heat Advisory", (short)1 },
                    { 57, (short)2, (short)19, "Heavy Freezing Spray Warning", (short)1 },
                    { 58, (short)3, (short)19, "Heavy Freezing Spray Watch", (short)1 },
                    { 59, (short)4, (short)18, "High Surf Advisory", (short)1 },
                    { 60, (short)2, (short)18, "High Surf Warning", (short)1 },
                    { 61, (short)2, (short)10, "High Wind Warning", (short)1 },
                    { 62, (short)3, (short)10, "High Wind Watch", (short)1 },
                    { 63, (short)2, (short)19, "Hurricane Force Wind Warning", (short)1 },
                    { 64, (short)3, (short)19, "Hurricane Force Wind Watch", (short)1 },
                    { 65, (short)2, (short)15, "Hurricane Warning", (short)1 },
                    { 66, (short)3, (short)15, "Hurricane Watch", (short)1 },
                    { 67, (short)6, (short)5, "Hydrologic Outlook", (short)1 },
                    { 68, (short)2, (short)6, "Ice Storm Warning", (short)1 },
                    { 69, (short)2, (short)6, "Lake Effect Snow Warning", (short)1 },
                    { 70, (short)4, (short)10, "Lake Wind Advisory", (short)1 },
                    { 71, (short)4, (short)5, "Lakeshore Flood Advisory", (short)1 },
                    { 72, (short)5, (short)5, "Lakeshore Flood Statement", (short)1 },
                    { 73, (short)2, (short)5, "Lakeshore Flood Warning", (short)1 },
                    { 74, (short)3, (short)5, "Lakeshore Flood Watch", (short)1 },
                    { 75, (short)2, (short)21, "Law Enforcement Warning", (short)1 },
                    { 76, (short)1, (short)21, "Local Area Emergency", (short)1 },
                    { 77, (short)4, (short)19, "Low Water Advisory", (short)1 },
                    { 78, (short)5, (short)19, "Marine Weather Statement", (short)1 },
                    { 79, (short)2, (short)21, "Nuclear Power Plant Warning", (short)1 },
                    { 80, (short)2, (short)21, "Radiological Hazard Warning", (short)1 },
                    { 81, (short)2, (short)14, "Red Flag Warning", (short)1 },
                    { 82, (short)5, (short)18, "Rip Current Statement", (short)1 },
                    { 83, (short)2, (short)2, "Severe Thunderstorm Warning", (short)1 },
                    { 84, (short)3, (short)2, "Severe Thunderstorm Watch", (short)1 },
                    { 85, (short)5, (short)2, "Severe Weather Statement", (short)1 },
                    { 86, (short)2, (short)21, "Shelter In Place Warning", (short)1 },
                    { 87, (short)6, (short)23, "Short Term Forecast", (short)1 },
                    { 88, (short)4, (short)19, "Small Craft Advisory", (short)1 },
                    { 89, (short)2, (short)6, "Snow Squall Warning", (short)1 },
                    { 90, (short)2, (short)19, "Special Marine Warning", (short)1 },
                    { 91, (short)5, (short)23, "Special Weather Statement", (short)1 },
                    { 92, (short)2, (short)16, "Storm Surge Warning", (short)1 },
                    { 93, (short)3, (short)16, "Storm Surge Watch", (short)1 },
                    { 94, (short)2, (short)19, "Storm Warning", (short)1 },
                    { 95, (short)3, (short)19, "Storm Watch", (short)1 },
                    { 96, (short)6, (short)22, "Test", (short)1 },
                    { 97, (short)2, (short)1, "Tornado Warning", (short)1 },
                    { 98, (short)3, (short)1, "Tornado Watch", (short)1 },
                    { 99, (short)5, (short)15, "Tropical Cyclone Local Statement", (short)1 },
                    { 100, (short)2, (short)15, "Tropical Storm Warning", (short)1 },
                    { 101, (short)3, (short)15, "Tropical Storm Watch", (short)1 },
                    { 102, (short)4, (short)17, "Tsunami Advisory", (short)1 },
                    { 103, (short)2, (short)17, "Tsunami Warning", (short)1 },
                    { 104, (short)3, (short)17, "Tsunami Watch", (short)1 },
                    { 105, (short)2, (short)15, "Typhoon Warning", (short)1 },
                    { 106, (short)3, (short)15, "Typhoon Watch", (short)1 },
                    { 107, (short)2, (short)23, "Volcano Warning", (short)1 },
                    { 108, (short)4, (short)10, "Wind Advisory", (short)1 },
                    { 109, (short)2, (short)6, "Winter Storm Warning", (short)1 },
                    { 110, (short)3, (short)6, "Winter Storm Watch", (short)1 },
                    { 111, (short)4, (short)6, "Winter Weather Advisory", (short)1 },
                    { 112, (short)6, (short)23, "weather", (short)4 },
                    { 113, (short)6, (short)23, "météo", (short)4 },
                    { 114, (short)6, (short)10, "wind", (short)4 },
                    { 115, (short)6, (short)10, "vent", (short)4 },
                    { 116, (short)6, (short)6, "snowfall", (short)4 },
                    { 117, (short)6, (short)6, "neige", (short)4 },
                    { 118, (short)6, (short)6, "winter storm", (short)4 },
                    { 119, (short)6, (short)6, "tempête hivernale", (short)4 },
                    { 120, (short)6, (short)6, "freezing rain", (short)4 },
                    { 121, (short)6, (short)6, "pluie verglaçante", (short)4 },
                    { 122, (short)6, (short)6, "blizzard", (short)4 },
                    { 123, (short)6, (short)6, "snow squall", (short)4 },
                    { 124, (short)6, (short)6, "bourrasques de neige", (short)4 },
                    { 125, (short)6, (short)6, "blowing snow", (short)4 },
                    { 126, (short)6, (short)6, "poudrerie", (short)4 },
                    { 127, (short)6, (short)4, "rainfall", (short)4 },
                    { 128, (short)6, (short)4, "pluie", (short)4 },
                    { 129, (short)6, (short)2, "thunderstorm", (short)4 },
                    { 130, (short)6, (short)2, "orage", (short)4 },
                    { 131, (short)6, (short)1, "tornado", (short)4 },
                    { 132, (short)6, (short)1, "tornade", (short)4 },
                    { 133, (short)6, (short)1, "waterspout", (short)4 },
                    { 134, (short)6, (short)1, "trombe marine", (short)4 },
                    { 135, (short)6, (short)11, "fog", (short)4 },
                    { 136, (short)6, (short)11, "brouillard", (short)4 },
                    { 137, (short)6, (short)7, "frost", (short)4 },
                    { 138, (short)6, (short)7, "gel", (short)4 },
                    { 139, (short)6, (short)7, "flash freeze", (short)4 },
                    { 140, (short)6, (short)7, "gel soudain", (short)4 },
                    { 141, (short)6, (short)8, "extreme cold", (short)4 },
                    { 142, (short)6, (short)8, "froid extrême", (short)4 },
                    { 143, (short)6, (short)8, "arctic outflow", (short)4 },
                    { 144, (short)6, (short)9, "heat", (short)4 },
                    { 145, (short)6, (short)9, "chaleur", (short)4 },
                    { 146, (short)6, (short)5, "flooding", (short)4 },
                    { 147, (short)6, (short)5, "inondation", (short)4 },
                    { 148, (short)6, (short)16, "storm surge", (short)4 },
                    { 149, (short)6, (short)16, "onde de tempête", (short)4 },
                    { 150, (short)6, (short)17, "tsunami", (short)4 },
                    { 151, (short)6, (short)15, "hurricane", (short)4 },
                    { 152, (short)6, (short)15, "ouragan", (short)4 },
                    { 153, (short)6, (short)15, "tropical storm", (short)4 },
                    { 154, (short)6, (short)15, "tempête tropicale", (short)4 },
                    { 155, (short)6, (short)12, "dust storm", (short)4 },
                    { 156, (short)6, (short)12, "tempête de poussière", (short)4 },
                    { 157, (short)6, (short)13, "air quality", (short)4 },
                    { 158, (short)6, (short)13, "qualité de l'air", (short)4 },
                    { 159, (short)6, (short)13, "smoke", (short)4 },
                    { 160, (short)6, (short)13, "fumée", (short)4 },
                    { 161, (short)6, (short)19, "marine", (short)4 },
                    { 162, (short)6, (short)19, "marine gale", (short)4 },
                    { 163, (short)6, (short)20, "avalanche", (short)4 },
                    { 164, (short)6, (short)22, "test", (short)4 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_Area",
                table: "weather_alert",
                column: "Area")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_AreaSourceId",
                table: "weather_alert",
                column: "AreaSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_CategoryId",
                table: "weather_alert",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_CertaintyId",
                table: "weather_alert",
                column: "CertaintyId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_EndReasonId",
                table: "weather_alert",
                column: "EndReasonId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_EndedDate",
                table: "weather_alert",
                column: "EndedDate");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_EventKindId",
                table: "weather_alert",
                column: "EventKindId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_EventTypeId",
                table: "weather_alert",
                column: "EventTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_IconPoint",
                table: "weather_alert",
                column: "IconPoint")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_LevelId",
                table: "weather_alert",
                column: "LevelId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_ResponseId",
                table: "weather_alert",
                column: "ResponseId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_SeverityId",
                table: "weather_alert",
                column: "SeverityId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_StatusId",
                table: "weather_alert",
                column: "StatusId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_UrgencyId",
                table: "weather_alert",
                column: "UrgencyId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_active",
                table: "weather_alert",
                columns: new[] { "ProviderId", "IsMarine" },
                filter: "\"EndedDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_area_part_Part",
                table: "weather_alert_area_part",
                column: "Part")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_area_part_WeatherAlertId",
                table: "weather_alert_area_part",
                column: "WeatherAlertId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_device_GpsDeviceId",
                table: "weather_alert_device",
                column: "GpsDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_device_LeftDate",
                table: "weather_alert_device",
                column: "LeftDate");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_device_LeftReasonId",
                table: "weather_alert_device",
                column: "LeftReasonId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_device_company_open",
                table: "weather_alert_device",
                columns: new[] { "CompanyId", "WeatherAlertId" },
                filter: "\"LeftDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_weather_alert_device_open",
                table: "weather_alert_device",
                columns: new[] { "WeatherAlertId", "GpsDeviceId" },
                unique: true,
                filter: "\"LeftDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_event_kind_StatusId",
                table: "weather_alert_event_kind",
                column: "StatusId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_event_type_DefaultLevelId",
                table: "weather_alert_event_type",
                column: "DefaultLevelId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_event_type_EventKindId",
                table: "weather_alert_event_type",
                column: "EventKindId");

            migrationBuilder.CreateIndex(
                name: "UX_weather_alert_event_type_name",
                table: "weather_alert_event_type",
                columns: new[] { "ProviderId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_weather_alert_feed_state_job",
                table: "weather_alert_feed_state",
                column: "Job",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_inbox_ReceivedDate",
                table: "weather_alert_inbox",
                column: "ReceivedDate");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_inbox_SourceId",
                table: "weather_alert_inbox",
                column: "SourceId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_inbox_pending",
                table: "weather_alert_inbox",
                column: "Id",
                filter: "\"ProcessedDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_message_MessageTypeId",
                table: "weather_alert_message",
                column: "MessageTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_message_ReceivedDate",
                table: "weather_alert_message",
                column: "ReceivedDate");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_message_StatusId",
                table: "weather_alert_message",
                column: "StatusId");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_message_WeatherAlertId",
                table: "weather_alert_message",
                column: "WeatherAlertId");

            migrationBuilder.CreateIndex(
                name: "UX_weather_alert_message_provider_id",
                table: "weather_alert_message",
                columns: new[] { "ProviderId", "ProviderMessageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_seen_file_SeenDate",
                table: "weather_alert_seen_file",
                column: "SeenDate");

            migrationBuilder.CreateIndex(
                name: "UX_weather_alert_seen_file_name",
                table: "weather_alert_seen_file",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_zone_Area",
                table: "weather_alert_zone",
                column: "Area")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_weather_alert_zone_KindId",
                table: "weather_alert_zone",
                column: "KindId");

            migrationBuilder.CreateIndex(
                name: "UX_weather_alert_zone_code",
                table: "weather_alert_zone",
                column: "Code",
                unique: true);

            // The seeded event types carry explicit ids, which does not move the identity sequence: move it past them, so the feeder's
            // first new type does not collide. The migration runs once (the history table), and the sequence only moves forward here.
            // Not a bare SELECT: EF's idempotent script wraps this in a PL/pgSQL DO block, where a SELECT with no
            // destination fails ("query has no destination for result data"). This form works in both contexts
            // and updates no rows because setval() never returns NULL.
            migrationBuilder.Sql(@"UPDATE weather_alert_event_type SET ""Id"" = ""Id"" WHERE (SELECT setval(pg_get_serial_sequence('weather_alert_event_type', 'Id'), (SELECT MAX(""Id"") FROM weather_alert_event_type))) IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

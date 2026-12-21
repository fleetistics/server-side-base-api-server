using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class MapIconsWeatherCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "map_icon_kind",
                columns: new[] { "Id", "CategoryId", "Key", "Name", "SortOrder" },
                values: new object[,]
                {
                    { (short)201, (short)3, "tornado", "Tornado", (short)1 },
                    { (short)202, (short)3, "severe_thunderstorm", "Severe Thunderstorm", (short)2 },
                    { (short)203, (short)3, "lightning", "Lightning", (short)3 },
                    { (short)204, (short)3, "rain", "Rain", (short)4 },
                    { (short)205, (short)3, "flood", "Flood", (short)5 },
                    { (short)206, (short)3, "winter_storm", "Winter Storm / Snow & Ice", (short)6 },
                    { (short)207, (short)3, "freeze", "Freeze / Frost", (short)7 },
                    { (short)208, (short)3, "cold", "Cold", (short)8 },
                    { (short)209, (short)3, "heat", "Heat", (short)9 },
                    { (short)210, (short)3, "wind", "Wind", (short)10 },
                    { (short)211, (short)3, "fog", "Fog", (short)11 },
                    { (short)212, (short)3, "dust", "Dust", (short)12 },
                    { (short)213, (short)3, "smoke", "Smoke / Air Quality", (short)13 },
                    { (short)214, (short)3, "fire", "Fire", (short)14 },
                    { (short)215, (short)3, "hurricane", "Hurricane / Tropical", (short)15 },
                    { (short)216, (short)3, "storm_surge", "Storm Surge", (short)16 },
                    { (short)217, (short)3, "tsunami", "Tsunami", (short)17 },
                    { (short)218, (short)3, "high_surf", "High Surf / Rip Current", (short)18 },
                    { (short)219, (short)3, "marine", "Marine", (short)19 },
                    { (short)220, (short)3, "avalanche", "Avalanche", (short)20 },
                    { (short)221, (short)3, "civil_emergency", "Civil Emergency", (short)21 },
                    { (short)222, (short)3, "test", "Test", (short)22 },
                    { (short)223, (short)3, "general", "General", (short)23 }
                });

            migrationBuilder.InsertData(
                table: "map_icon_state",
                columns: new[] { "Id", "CategoryId", "Key", "Name", "SortOrder" },
                values: new object[,]
                {
                    { (short)201, (short)3, "emergency", "Emergency", (short)1 },
                    { (short)202, (short)3, "warning", "Warning", (short)2 },
                    { (short)203, (short)3, "watch", "Watch", (short)3 },
                    { (short)204, (short)3, "advisory", "Advisory", (short)4 },
                    { (short)205, (short)3, "statement", "Statement", (short)5 },
                    { (short)206, (short)3, "other", "Other", (short)6 }
                });

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)1,
                column: "MapIconKindId",
                value: (short)201);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)2,
                column: "MapIconKindId",
                value: (short)202);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)3,
                column: "MapIconKindId",
                value: (short)203);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)4,
                column: "MapIconKindId",
                value: (short)204);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)5,
                column: "MapIconKindId",
                value: (short)205);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)6,
                column: "MapIconKindId",
                value: (short)206);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)7,
                column: "MapIconKindId",
                value: (short)207);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)8,
                column: "MapIconKindId",
                value: (short)208);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)9,
                column: "MapIconKindId",
                value: (short)209);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)10,
                column: "MapIconKindId",
                value: (short)210);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)11,
                column: "MapIconKindId",
                value: (short)211);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)12,
                column: "MapIconKindId",
                value: (short)212);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)13,
                column: "MapIconKindId",
                value: (short)213);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)14,
                column: "MapIconKindId",
                value: (short)214);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)15,
                column: "MapIconKindId",
                value: (short)215);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)16,
                column: "MapIconKindId",
                value: (short)216);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)17,
                column: "MapIconKindId",
                value: (short)217);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)18,
                column: "MapIconKindId",
                value: (short)218);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)19,
                column: "MapIconKindId",
                value: (short)219);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)20,
                column: "MapIconKindId",
                value: (short)220);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)21,
                column: "MapIconKindId",
                value: (short)221);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)22,
                column: "MapIconKindId",
                value: (short)222);

            migrationBuilder.UpdateData(
                table: "weather_alert_event_kind",
                keyColumn: "Id",
                keyValue: (short)23,
                column: "MapIconKindId",
                value: (short)223);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}

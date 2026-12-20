using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Existing class changed (db_model.Contacts.CompanyLocation, table crm_company_location): two nullable columns, WGS84 Latitude and Longitude of the address,
    // for the map weather forecast of "All assets" (companyMapWeather_v2_plan.md). Existing rows stay null. Approved by the user on 20 Dec 2026 as its own migration.
    // Regenerated after merging main (geocoding, weather alerts nearby, audit logs): it follows 20261218132927_GeocodingCreate. Down is empty on purpose: migrations here never drop columns.
    /// <inheritdoc />
    public partial class UpdateCompanyLocationAddCoordinates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "crm_company_location",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "crm_company_location",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

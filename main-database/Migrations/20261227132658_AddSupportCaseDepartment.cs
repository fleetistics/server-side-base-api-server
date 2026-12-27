using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddSupportCaseDepartment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<short>(
                name: "DepartmentId",
                table: "support_case_internal",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "TypeId",
                table: "support_case_internal",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_support_case_internal_department",
                table: "support_case_internal",
                sql: "\"DepartmentId\" BETWEEN 1 AND 4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_support_case_internal_type",
                table: "support_case_internal",
                sql: "\"TypeId\" BETWEEN 1 AND 11");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_support_case_internal_department",
                table: "support_case_internal");

            migrationBuilder.DropCheckConstraint(
                name: "CK_support_case_internal_type",
                table: "support_case_internal");
        }
    }
}

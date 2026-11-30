using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class UserMessageCategoryPriorityStar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsStarred",
                table: "user_message2user",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<short>(
                name: "CategoryId",
                table: "user_message",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "PriorityId",
                table: "user_message",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Subject",
                table: "user_message",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ToUserGroupId",
                table: "user_message",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "user_message_category",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_message_category", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "user_message_priority",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_message_priority", x => x.Id);
                });

            migrationBuilder.Sql(@"
INSERT INTO user_message_category (""Id"", ""Name"") VALUES (1, 'work order'), (2, 'alert'), (3, 'general'), (4, 'maintenance'), (5, 'dispatch'), (6, 'safety')
ON CONFLICT (""Id"") DO NOTHING;
INSERT INTO user_message_priority (""Id"", ""Name"") VALUES (1, 'Low'), (2, 'Normal'), (3, 'High Priority')
ON CONFLICT (""Id"") DO NOTHING;
INSERT INTO user_message2user_status (""Id"", ""Name"") VALUES (1, 'Read'), (2, 'Unread'), (3, 'Archived')
ON CONFLICT (""Id"") DO NOTHING;");

            migrationBuilder.CreateIndex(
                name: "IX_user_message_CategoryId",
                table: "user_message",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_user_message_PriorityId",
                table: "user_message",
                column: "PriorityId");

            migrationBuilder.AddForeignKey(
                name: "FK_user_message_user_message_category_CategoryId",
                table: "user_message",
                column: "CategoryId",
                principalTable: "user_message_category",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_user_message_user_message_priority_PriorityId",
                table: "user_message",
                column: "PriorityId",
                principalTable: "user_message_priority",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_user_message_user_message_category_CategoryId",
                table: "user_message");

            migrationBuilder.DropForeignKey(
                name: "FK_user_message_user_message_priority_PriorityId",
                table: "user_message");

            migrationBuilder.DropIndex(
                name: "IX_user_message_CategoryId",
                table: "user_message");

            migrationBuilder.DropIndex(
                name: "IX_user_message_PriorityId",
                table: "user_message");

            migrationBuilder.DropTable(name: "user_message_category");
            migrationBuilder.DropTable(name: "user_message_priority");

            migrationBuilder.Sql(@"DELETE FROM user_message2user_status WHERE ""Id"" IN (2, 3);");

            migrationBuilder.DropColumn(name: "IsStarred", table: "user_message2user");
            migrationBuilder.DropColumn(name: "CategoryId", table: "user_message");
            migrationBuilder.DropColumn(name: "PriorityId", table: "user_message");
            migrationBuilder.DropColumn(name: "Subject", table: "user_message");
            migrationBuilder.DropColumn(name: "ToUserGroupId", table: "user_message");
        }
    }
}

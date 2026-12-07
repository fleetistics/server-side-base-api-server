using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace main_database.Migrations
{
    // Data-only change, approved separately: UserMessage2UserStatus.Unread moves from 2 to 0 (db-model constant changed
    // in 312da8e; the portal and BLT clients use Unread = 0 too). The lookup row 2 'Unread' becomes 0 'Unread', and every
    // user_message2user row that is unread (StatusId 2) is moved to 0. No schema change: StatusId has no FK to the lookup
    // table. Safe to re-run.
    //
    // The moved rows get a new LatestUpdate from the update trigger, so the mission context delta sends those messages
    // to clients once more, now with UserReadStatusId 0.
    /// <inheritdoc />
    public partial class UpdateUserMessage2UserStatusUnreadToZero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
INSERT INTO user_message2user_status (""Id"", ""Name"") VALUES (0, 'Unread')
ON CONFLICT (""Id"") DO NOTHING;
UPDATE user_message2user SET ""StatusId"" = 0 WHERE ""StatusId"" = 2;
DELETE FROM user_message2user_status WHERE ""Id"" = 2;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
INSERT INTO user_message2user_status (""Id"", ""Name"") VALUES (2, 'Unread')
ON CONFLICT (""Id"") DO NOTHING;
UPDATE user_message2user SET ""StatusId"" = 2 WHERE ""StatusId"" = 0;
DELETE FROM user_message2user_status WHERE ""Id"" = 0;");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class AddSecurityPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "user_password_history",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    ReplacedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_password_history", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_password_history_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "audit_action_type",
                columns: new[] { "Id", "CategoryId", "Name" },
                values: new object[] { (short)53, (short)2, "Security settings changed" });

            migrationBuilder.InsertData(
                table: "mfa_challenge_kind",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)4, "ConfirmEmail" });

            migrationBuilder.UpdateData(
                table: "settings_entry",
                keyColumn: "Id",
                keyValue: 1,
                column: "Value",
                value: "{\"password\":{\"minLength\":8,\"requireUpperAndLowerCase\":false,\"requireNumber\":false,\"requireSymbol\":false,\"disallowNameOrEmail\":true,\"screenAgainstBreachedLists\":true,\"resetFrequencyDays\":90,\"historyCount\":0,\"minAgeDays\":1},\"twoFactor\":{\"required\":false,\"requiredSinceUtc\":null,\"appliesTo\":1,\"allowAuthenticatorApp\":true,\"allowEmailOneTimeCode\":true,\"allowBackupCodes\":true,\"allowSmsMessage\":true,\"allowSecurityKeyPasskey\":true,\"enrollmentGraceDays\":7,\"rememberDeviceDays\":30},\"emailDomain\":{\"domainOnlyAccounts\":true,\"justInTimeProvisioning\":true,\"scimDirectorySync\":false},\"sessions\":{\"idleTimeoutMinutes\":30,\"maxSessionHours\":12,\"concurrentSessions\":3,\"lockoutAttempts\":5,\"lockoutMinutes\":15,\"stepUpReauthentication\":true,\"ipAllowlistEnabled\":false,\"geoBlockingEnabled\":true,\"deviceTrustForAdminRoles\":true,\"captchaOnRepeatedFailures\":true,\"captchaAfterFailedAttempts\":3}}");

            migrationBuilder.CreateIndex(
                name: "IX_user_password_history_UserId",
                table: "user_password_history",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "audit_action_type",
                keyColumn: "Id",
                keyValue: (short)53);

            migrationBuilder.DeleteData(
                table: "mfa_challenge_kind",
                keyColumn: "Id",
                keyValue: (short)4);

            migrationBuilder.UpdateData(
                table: "settings_entry",
                keyColumn: "Id",
                keyValue: 1,
                column: "Value",
                value: "{\"password\":{\"minLength\":12,\"requireUpperAndLowerCase\":true,\"requireNumber\":true,\"requireSymbol\":true,\"disallowNameOrEmail\":true,\"screenAgainstBreachedLists\":true,\"resetFrequencyDays\":90,\"historyCount\":5,\"minAgeDays\":1},\"twoFactor\":{\"required\":true,\"appliesTo\":1,\"allowAuthenticatorApp\":true,\"allowEmailOneTimeCode\":false,\"allowBackupCodes\":true,\"allowSmsMessage\":true,\"allowSecurityKeyPasskey\":true,\"enrollmentGraceDays\":7,\"rememberDeviceDays\":30},\"emailDomain\":{\"domainOnlyAccounts\":true,\"justInTimeProvisioning\":true,\"scimDirectorySync\":false},\"sessions\":{\"idleTimeoutMinutes\":30,\"maxSessionHours\":12,\"concurrentSessions\":3,\"lockoutAttempts\":5,\"lockoutMinutes\":15,\"stepUpReauthentication\":true,\"ipAllowlistEnabled\":false,\"geoBlockingEnabled\":true,\"deviceTrustForAdminRoles\":true,\"captchaOnRepeatedFailures\":true,\"captchaAfterFailedAttempts\":3}}");
        }
    }
}

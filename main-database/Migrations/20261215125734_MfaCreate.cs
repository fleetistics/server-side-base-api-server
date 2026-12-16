using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace main_database.Migrations
{
    /// <inheritdoc />
    public partial class MfaCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mfa_challenge_kind",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mfa_challenge_kind", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mfa_event_type",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mfa_event_type", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mfa_method_type",
                columns: table => new
                {
                    Id = table.Column<short>(type: "smallint", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mfa_method_type", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "mfa_trusted_device",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    TokenHash = table.Column<byte[]>(type: "bytea", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SessionSourceId = table.Column<short>(type: "smallint", nullable: false),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastUsedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpirationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RevokedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mfa_trusted_device", x => x.Id);
                    table.CheckConstraint("CK_mfa_trusted_device_token_hash_size", "octet_length(\"TokenHash\") = 32");
                    table.ForeignKey(
                        name: "FK_mfa_trusted_device_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mfa_event",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: true),
                    TypeId = table.Column<short>(type: "smallint", nullable: false),
                    ChallengeIdHash = table.Column<byte[]>(type: "bytea", nullable: true),
                    Ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mfa_event", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mfa_event_mfa_event_type_TypeId",
                        column: x => x.TypeId,
                        principalTable: "mfa_event_type",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_mfa_event_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "mfa_challenge",
                columns: table => new
                {
                    ChallengeIdHash = table.Column<byte[]>(type: "bytea", nullable: false),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    KindId = table.Column<short>(type: "smallint", nullable: false),
                    MethodId = table.Column<short>(type: "smallint", nullable: false),
                    CodeHash = table.Column<byte[]>(type: "bytea", nullable: false),
                    PkceHash = table.Column<byte[]>(type: "bytea", nullable: true),
                    PendingLogin = table.Column<string>(type: "jsonb", nullable: true),
                    ClientIp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Attempts = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    ResendCount = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    CreationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastSentDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpirationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ConsumedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    InvalidatedDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mfa_challenge", x => x.ChallengeIdHash);
                    table.CheckConstraint("CK_mfa_challenge_hash_sizes", "octet_length(\"ChallengeIdHash\") = 32 AND octet_length(\"CodeHash\") = 32 AND (\"PkceHash\" IS NULL OR octet_length(\"PkceHash\") = 32)");
                    table.ForeignKey(
                        name: "FK_mfa_challenge_mfa_challenge_kind_KindId",
                        column: x => x.KindId,
                        principalTable: "mfa_challenge_kind",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_mfa_challenge_mfa_method_type_MethodId",
                        column: x => x.MethodId,
                        principalTable: "mfa_method_type",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_mfa_challenge_user_UserId",
                        column: x => x.UserId,
                        principalTable: "user",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mfa_session_trusted_device",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserSessionId = table.Column<int>(type: "integer", nullable: false),
                    MfaTrustedDeviceId = table.Column<int>(type: "integer", nullable: false),
                    LatestUpdate = table.Column<DateTime>(type: "timestamp with time zone", rowVersion: true, nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mfa_session_trusted_device", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mfa_session_trusted_device_mfa_trusted_device_MfaTrustedDev~",
                        column: x => x.MfaTrustedDeviceId,
                        principalTable: "mfa_trusted_device",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_mfa_session_trusted_device_user_session_UserSessionId",
                        column: x => x.UserSessionId,
                        principalTable: "user_session",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "mfa_challenge_kind",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "Login" },
                    { (short)2, "EnableMfa" },
                    { (short)3, "DisableMfa" }
                });

            migrationBuilder.InsertData(
                table: "mfa_event_type",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (short)1, "ChallengeIssued" },
                    { (short)2, "CodeSent" },
                    { (short)3, "SendFailed" },
                    { (short)4, "CodeFailed" },
                    { (short)5, "Locked" },
                    { (short)6, "Resent" },
                    { (short)7, "Succeeded" },
                    { (short)8, "DeviceTrusted" },
                    { (short)9, "DeviceRevoked" },
                    { (short)10, "MfaEnabled" },
                    { (short)11, "MfaDisabled" }
                });

            migrationBuilder.InsertData(
                table: "mfa_method_type",
                columns: new[] { "Id", "Name" },
                values: new object[] { (short)1, "Email" });

            migrationBuilder.CreateIndex(
                name: "IX_mfa_challenge_CreationDate",
                table: "mfa_challenge",
                column: "CreationDate");

            migrationBuilder.CreateIndex(
                name: "IX_mfa_challenge_KindId",
                table: "mfa_challenge",
                column: "KindId");

            migrationBuilder.CreateIndex(
                name: "IX_mfa_challenge_MethodId",
                table: "mfa_challenge",
                column: "MethodId");

            migrationBuilder.CreateIndex(
                name: "IX_mfa_challenge_open",
                table: "mfa_challenge",
                columns: new[] { "UserId", "KindId" },
                filter: "\"ConsumedDate\" IS NULL AND \"InvalidatedDate\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_mfa_challenge_UserId",
                table: "mfa_challenge",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_mfa_event_CreationDate",
                table: "mfa_event",
                column: "CreationDate");

            migrationBuilder.CreateIndex(
                name: "IX_mfa_event_TypeId",
                table: "mfa_event",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_mfa_event_UserId_TypeId_CreationDate",
                table: "mfa_event",
                columns: new[] { "UserId", "TypeId", "CreationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_mfa_session_trusted_device_MfaTrustedDeviceId",
                table: "mfa_session_trusted_device",
                column: "MfaTrustedDeviceId");

            migrationBuilder.CreateIndex(
                name: "UX_mfa_session_trusted_device_session",
                table: "mfa_session_trusted_device",
                column: "UserSessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_mfa_trusted_device_UserId",
                table: "mfa_trusted_device",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "UX_mfa_trusted_device_token",
                table: "mfa_trusted_device",
                column: "TokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Written by hand: EF's NoDropMigrationsModelDiffer leaves drops out. Children first. Only for undoing a migration that
            // nothing depends on yet (the MFA tables hold only short-lived data and audit rows).
            migrationBuilder.DropTable(name: "mfa_session_trusted_device");
            migrationBuilder.DropTable(name: "mfa_challenge");
            migrationBuilder.DropTable(name: "mfa_event");
            migrationBuilder.DropTable(name: "mfa_trusted_device");
            migrationBuilder.DropTable(name: "mfa_challenge_kind");
            migrationBuilder.DropTable(name: "mfa_event_type");
            migrationBuilder.DropTable(name: "mfa_method_type");
        }
    }
}

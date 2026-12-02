using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fookbase.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MoveBirthdayVisibilityToPrivacySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE "UserProfiles", "UserPrivacySettings" IN ACCESS EXCLUSIVE MODE;
                """);

            migrationBuilder.AddColumn<int>(
                name: "BirthdayVisibility",
                table: "UserPrivacySettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("""
                INSERT INTO "UserPrivacySettings" (
                    "UserId", "DefaultPostPrivacy", "FriendRequestPolicy", "FriendListVisibility",
                    "FollowListVisibility", "BirthdayVisibility", "CreatedAtUtc", "UpdatedAtUtc")
                SELECT
                    profile."UserId", 0, 0, 0, 0, profile."BirthdayVisibility", CURRENT_TIMESTAMP, CURRENT_TIMESTAMP
                FROM "UserProfiles" AS profile
                ON CONFLICT ("UserId") DO UPDATE
                SET "BirthdayVisibility" = EXCLUDED."BirthdayVisibility";
                """);

            migrationBuilder.DropColumn(
                name: "BirthdayVisibility",
                table: "UserProfiles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE "UserProfiles", "UserPrivacySettings" IN ACCESS EXCLUSIVE MODE;
                """);

            migrationBuilder.AddColumn<int>(
                name: "BirthdayVisibility",
                table: "UserProfiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("""
                UPDATE "UserProfiles" AS profile
                SET "BirthdayVisibility" = settings."BirthdayVisibility"
                FROM "UserPrivacySettings" AS settings
                WHERE settings."UserId" = profile."UserId";
                """);

            migrationBuilder.DropColumn(
                name: "BirthdayVisibility",
                table: "UserPrivacySettings");
        }
    }
}

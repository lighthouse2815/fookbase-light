using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fookbase.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveUserProfileUsername : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE "AspNetUsers" IN SHARE MODE;
                LOCK TABLE "UserProfiles" IN ACCESS EXCLUSIVE MODE;

                DO $migration$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM "UserProfiles" AS profile
                        JOIN "AspNetUsers" AS account ON account."Id" = profile."UserId"
                        WHERE profile."Username" IS DISTINCT FROM account."UserName"
                    ) THEN
                        RAISE EXCEPTION 'UserProfiles.Username differs from AspNetUsers.UserName. Reconcile the values before removing the profile column.';
                    END IF;
                END
                $migration$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_UserProfiles_Username",
                table: "UserProfiles");

            migrationBuilder.DropColumn(
                name: "Username",
                table: "UserProfiles");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                LOCK TABLE "AspNetUsers" IN SHARE MODE;
                LOCK TABLE "UserProfiles" IN ACCESS EXCLUSIVE MODE;
                """);

            migrationBuilder.AddColumn<string>(
                name: "Username",
                table: "UserProfiles",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "UserProfiles" AS profile
                SET "Username" = account."UserName"
                FROM "AspNetUsers" AS account
                WHERE account."Id" = profile."UserId";
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Username",
                table: "UserProfiles",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserProfiles_Username",
                table: "UserProfiles",
                column: "Username",
                unique: true);

            migrationBuilder.Sql("""
                CREATE INDEX "IX_UserProfiles_SearchUsernameTrgm"
                ON "UserProfiles" USING gin ("Username" gin_trgm_ops);
                """);
        }
    }
}

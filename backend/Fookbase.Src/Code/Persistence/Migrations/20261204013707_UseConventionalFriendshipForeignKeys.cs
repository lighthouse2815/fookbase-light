using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fookbase.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UseConventionalFriendshipForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "UserId2",
                table: "Friendships",
                newName: "User2Id");

            migrationBuilder.RenameColumn(
                name: "UserId1",
                table: "Friendships",
                newName: "User1Id");

            migrationBuilder.RenameIndex(
                name: "IX_Friendships_UserId2",
                table: "Friendships",
                newName: "IX_Friendships_User2Id");

            migrationBuilder.RenameIndex(
                name: "IX_Friendships_UserId1_UserId2",
                table: "Friendships",
                newName: "IX_Friendships_User1Id_User2Id");

            migrationBuilder.RenameIndex(
                name: "IX_Friendships_UserId1",
                table: "Friendships",
                newName: "IX_Friendships_User1Id");

            migrationBuilder.Sql("""
                ALTER TABLE "Friendships" RENAME CONSTRAINT "FK_Friendships_AspNetUsers_UserId1" TO "FK_Friendships_AspNetUsers_User1Id";
                ALTER TABLE "Friendships" RENAME CONSTRAINT "FK_Friendships_AspNetUsers_UserId2" TO "FK_Friendships_AspNetUsers_User2Id";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "User2Id",
                table: "Friendships",
                newName: "UserId2");

            migrationBuilder.RenameColumn(
                name: "User1Id",
                table: "Friendships",
                newName: "UserId1");

            migrationBuilder.RenameIndex(
                name: "IX_Friendships_User2Id",
                table: "Friendships",
                newName: "IX_Friendships_UserId2");

            migrationBuilder.RenameIndex(
                name: "IX_Friendships_User1Id_User2Id",
                table: "Friendships",
                newName: "IX_Friendships_UserId1_UserId2");

            migrationBuilder.RenameIndex(
                name: "IX_Friendships_User1Id",
                table: "Friendships",
                newName: "IX_Friendships_UserId1");

            migrationBuilder.Sql("""
                ALTER TABLE "Friendships" RENAME CONSTRAINT "FK_Friendships_AspNetUsers_User1Id" TO "FK_Friendships_AspNetUsers_UserId1";
                ALTER TABLE "Friendships" RENAME CONSTRAINT "FK_Friendships_AspNetUsers_User2Id" TO "FK_Friendships_AspNetUsers_UserId2";
                """);
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fookbase.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSystemAnnouncements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SystemAnnouncements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    SenderUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SenderUsername = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    RecipientCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SystemAnnouncements", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_EntityId",
                table: "Notifications",
                column: "EntityId",
                filter: "\"EntityType\" = 11");

            migrationBuilder.CreateIndex(
                name: "IX_SystemAnnouncements_CreatedAtUtc_Id",
                table: "SystemAnnouncements",
                columns: new[] { "CreatedAtUtc", "Id" },
                descending: new bool[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM "Notifications"
                USING "SystemAnnouncements"
                WHERE "Notifications"."EntityType" = 11
                    AND "Notifications"."EntityId" = "SystemAnnouncements"."Id";
                """);

            migrationBuilder.DropTable(
                name: "SystemAnnouncements");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_EntityId",
                table: "Notifications");
        }
    }
}

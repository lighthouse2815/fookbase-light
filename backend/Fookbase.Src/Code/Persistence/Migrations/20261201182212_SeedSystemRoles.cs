using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fookbase.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeedSystemRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO "AspNetRoles" ("Id", "Name", "NormalizedName", "ConcurrencyStamp")
                VALUES
                    (gen_random_uuid(), 'User', 'USER', gen_random_uuid()::text),
                    (gen_random_uuid(), 'Admin', 'ADMIN', gen_random_uuid()::text)
                ON CONFLICT ("NormalizedName") DO NOTHING;

                INSERT INTO "AspNetUserRoles" ("UserId", "RoleId")
                SELECT u."Id", r."Id"
                FROM "AspNetUsers" AS u
                CROSS JOIN "AspNetRoles" AS r
                WHERE r."NormalizedName" = 'USER'
                ON CONFLICT ("UserId", "RoleId") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Keep roles and assignments that may also be used or managed outside this migration.
        }
    }
}

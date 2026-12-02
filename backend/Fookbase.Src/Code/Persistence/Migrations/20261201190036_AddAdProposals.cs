using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fookbase.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAdProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceProposalId",
                table: "AdBanners",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AdProposals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SponsorName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    AltText = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    MediaId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RejectionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdProposals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdProposals_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdProposals_MediaAssets_MediaId",
                        column: x => x.MediaId,
                        principalTable: "MediaAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdBanners_SourceProposalId",
                table: "AdBanners",
                column: "SourceProposalId");

            migrationBuilder.CreateIndex(
                name: "IX_AdProposals_MediaId",
                table: "AdProposals",
                column: "MediaId");

            migrationBuilder.CreateIndex(
                name: "IX_AdProposals_Status_CreatedAtUtc_Id",
                table: "AdProposals",
                columns: new[] { "Status", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_AdProposals_UserId_CreatedAtUtc_Id",
                table: "AdProposals",
                columns: new[] { "UserId", "CreatedAtUtc", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_AdBanners_AdProposals_SourceProposalId",
                table: "AdBanners",
                column: "SourceProposalId",
                principalTable: "AdProposals",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AdBanners_AdProposals_SourceProposalId",
                table: "AdBanners");

            migrationBuilder.DropTable(
                name: "AdProposals");

            migrationBuilder.DropIndex(
                name: "IX_AdBanners_SourceProposalId",
                table: "AdBanners");

            migrationBuilder.DropColumn(
                name: "SourceProposalId",
                table: "AdBanners");
        }
    }
}

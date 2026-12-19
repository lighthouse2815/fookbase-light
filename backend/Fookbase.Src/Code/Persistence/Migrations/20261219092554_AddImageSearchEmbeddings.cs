using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fookbase.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImageSearchEmbeddings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<float[]>(
                name: "ImageEmbedding",
                table: "MediaAssets",
                type: "real[]",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageEmbeddingModel",
                table: "MediaAssets",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ImageEmbeddingRetryAtUtc",
                table: "MediaAssets",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ImageEmbedding",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "ImageEmbeddingModel",
                table: "MediaAssets");

            migrationBuilder.DropColumn(
                name: "ImageEmbeddingRetryAtUtc",
                table: "MediaAssets");
        }
    }
}

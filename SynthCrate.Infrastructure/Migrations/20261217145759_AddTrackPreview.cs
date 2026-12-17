using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SynthCrate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackPreview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PreviewBitrateKbps",
                table: "tracks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreviewDurationMs",
                table: "tracks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreviewObjectKey",
                table: "tracks",
                type: "varchar(256)",
                maxLength: 256,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "PreviewReadyAt",
                table: "tracks",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreviewStartMs",
                table: "tracks",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PreviewBitrateKbps",
                table: "tracks");

            migrationBuilder.DropColumn(
                name: "PreviewDurationMs",
                table: "tracks");

            migrationBuilder.DropColumn(
                name: "PreviewObjectKey",
                table: "tracks");

            migrationBuilder.DropColumn(
                name: "PreviewReadyAt",
                table: "tracks");

            migrationBuilder.DropColumn(
                name: "PreviewStartMs",
                table: "tracks");
        }
    }
}

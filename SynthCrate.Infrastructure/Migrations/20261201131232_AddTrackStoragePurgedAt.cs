using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SynthCrate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackStoragePurgedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "StoragePurgedAt",
                table: "tracks",
                type: "datetime(6)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StoragePurgedAt",
                table: "tracks");
        }
    }
}

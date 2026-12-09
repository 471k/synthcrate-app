using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SynthCrate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogSearchIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ftx_tracks_title",
                table: "tracks",
                column: "Title")
                .Annotation("MySql:FullTextIndex", true);

            migrationBuilder.CreateIndex(
                name: "ftx_releases_title",
                table: "releases",
                column: "Title")
                .Annotation("MySql:FullTextIndex", true);

            migrationBuilder.CreateIndex(
                name: "ftx_artists_name",
                table: "artists",
                columns: new[] { "FirstName", "LastName" })
                .Annotation("MySql:FullTextIndex", true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ftx_tracks_title",
                table: "tracks");

            migrationBuilder.DropIndex(
                name: "ftx_releases_title",
                table: "releases");

            migrationBuilder.DropIndex(
                name: "ftx_artists_name",
                table: "artists");
        }
    }
}

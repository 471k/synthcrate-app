using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SynthCrate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGenreIsActiveSubGenreAndSeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SubGenreId",
                table: "tracks",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "genres",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: true);

            migrationBuilder.InsertData(
                table: "genres",
                columns: new[] { "Id", "IsActive", "Name", "ParentGenreId", "Slug" },
                values: new object[,]
                {
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000001"), true, "Afro & Latin", null, "afro-and-latin" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000002"), true, "Ambient / Experimental", null, "ambient-experimental" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000003"), true, "Bass / Club", null, "bass-club" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000004"), true, "Dance / Pop", null, "dance-pop" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000005"), true, "Downtempo", null, "downtempo" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000006"), true, "Drum & Bass", null, "drum-and-bass" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000007"), true, "Electro", null, "electro" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000008"), true, "Electronica", null, "electronica" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000009"), true, "Hard Dance", null, "hard-dance" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000a"), true, "House", null, "house" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000b"), true, "Indie Dance", null, "indie-dance" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000c"), true, "Melodic House & Techno", null, "melodic-house-and-techno" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000d"), true, "Synthwave", null, "synthwave" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000e"), true, "Techno", null, "techno" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000f"), true, "Trance", null, "trance" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000101"), true, "Afro House", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000001"), "afro-and-latin-afro-house" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000102"), true, "Amapiano", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000001"), "afro-and-latin-amapiano" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000103"), true, "Brazilian Funk", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000001"), "afro-and-latin-brazilian-funk" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000104"), true, "Latin Electronic", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000001"), "afro-and-latin-latin-electronic" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000301"), true, "140 / Grime", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000003"), "bass-club-140-grime" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000302"), true, "Breaks / UK Bass", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000003"), "bass-club-breaks-uk-bass" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000303"), true, "Dubstep", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000003"), "bass-club-dubstep" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000304"), true, "Trap / Future Bass", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000003"), "bass-club-trap-future-bass" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000305"), true, "UK Garage / Bassline", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000003"), "bass-club-uk-garage-bassline" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000401"), true, "Mainstage", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000004"), "dance-pop-mainstage" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000501"), true, "Chillout", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000005"), "downtempo-chillout" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000502"), true, "Lo-fi", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000005"), "downtempo-lo-fi" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000601"), true, "Jump Up", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000006"), "drum-and-bass-jump-up" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000602"), true, "Liquid", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000006"), "drum-and-bass-liquid" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000603"), true, "Neurofunk", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000006"), "drum-and-bass-neurofunk" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000901"), true, "Hardcore", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000009"), "hard-dance-hardcore" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000902"), true, "Hardstyle", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000009"), "hard-dance-hardstyle" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000903"), true, "Neo Rave", new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000009"), "hard-dance-neo-rave" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a01"), true, "Bass House", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000a"), "house-bass-house" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a02"), true, "Deep House", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000a"), "house-deep-house" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a03"), true, "Funky House", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000a"), "house-funky-house" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a04"), true, "Jackin House", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000a"), "house-jackin-house" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a05"), true, "Melodic House", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000a"), "house-melodic-house" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a06"), true, "Organic House", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000a"), "house-organic-house" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a07"), true, "Progressive House", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000a"), "house-progressive-house" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a08"), true, "Tech House", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000a"), "house-tech-house" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000b01"), true, "Indie Tech", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000b"), "indie-dance-indie-tech" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000b02"), true, "Nu Disco / Disco", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000b"), "indie-dance-nu-disco-disco" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000d01"), true, "Darksynth", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000d"), "synthwave-darksynth" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000d02"), true, "Outrun", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000d"), "synthwave-outrun" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000e01"), true, "Hard Techno", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000e"), "techno-hard-techno" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000e02"), true, "Minimal / Deep Tech", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000e"), "techno-minimal-deep-tech" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000e03"), true, "Peak Time / Driving", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000e"), "techno-peak-time-driving" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000e04"), true, "Raw / Deep / Hypnotic", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000e"), "techno-raw-deep-hypnotic" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000f01"), true, "Main Floor", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000f"), "trance-main-floor" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000f02"), true, "Psy-Trance", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000f"), "trance-psy-trance" },
                    { new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000f03"), true, "Raw / Deep / Hypnotic", new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000f"), "trance-raw-deep-hypnotic" }
                });

            migrationBuilder.CreateIndex(
                name: "ix_tracks_sub_genre_id",
                table: "tracks",
                column: "SubGenreId");

            migrationBuilder.CreateIndex(
                name: "ix_genres_is_active_name",
                table: "genres",
                columns: new[] { "IsActive", "Name" });

            migrationBuilder.AddForeignKey(
                name: "FK_tracks_genres_SubGenreId",
                table: "tracks",
                column: "SubGenreId",
                principalTable: "genres",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_tracks_genres_SubGenreId",
                table: "tracks");

            migrationBuilder.DropIndex(
                name: "ix_tracks_sub_genre_id",
                table: "tracks");

            migrationBuilder.DropIndex(
                name: "ix_genres_is_active_name",
                table: "genres");

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000002"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000007"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000008"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000c"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000101"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000102"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000103"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000104"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000301"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000302"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000303"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000304"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000305"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000401"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000501"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000502"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000601"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000602"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000603"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000901"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000902"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000903"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a01"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a02"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a03"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a04"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a05"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a06"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a07"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000a08"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000b01"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000b02"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000d01"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000d02"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000e01"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000e02"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000e03"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000e04"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000f01"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000f02"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000f03"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000001"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000003"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000004"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000005"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000006"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-000000000009"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000a"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000b"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000d"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000e"));

            migrationBuilder.DeleteData(
                table: "genres",
                keyColumn: "Id",
                keyValue: new Guid("5c7a9e10-3b2d-4f61-8a0c-00000000000f"));

            migrationBuilder.DropColumn(
                name: "SubGenreId",
                table: "tracks");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "genres");
        }
    }
}

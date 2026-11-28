using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SynthCrate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUploadAbuseControls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "InspectionPending",
                table: "tracks",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "PreviewBytes",
                table: "tracks",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublishBlockedReason",
                table: "tracks",
                type: "varchar(300)",
                maxLength: 300,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "RenditionBytes",
                table: "tracks",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "creator_limit_overrides",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ArtistId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    LimitKey = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Value = table.Column<long>(type: "bigint", nullable: false),
                    SetByUserId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    SetAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_creator_limit_overrides", x => x.Id);
                    table.ForeignKey(
                        name: "FK_creator_limit_overrides_artists_ArtistId",
                        column: x => x.ArtistId,
                        principalTable: "artists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "upload_starts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ArtistId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    TrackId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    IncomingKey = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    StartedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_upload_starts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_upload_starts_artists_ArtistId",
                        column: x => x.ArtistId,
                        principalTable: "artists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_upload_starts_tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_creator_limit_overrides_artist_id_limit_key",
                table: "creator_limit_overrides",
                columns: new[] { "ArtistId", "LimitKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_upload_starts_artist_id_started_at",
                table: "upload_starts",
                columns: new[] { "ArtistId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "ix_upload_starts_track_id_completed_at",
                table: "upload_starts",
                columns: new[] { "TrackId", "CompletedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "creator_limit_overrides");

            migrationBuilder.DropTable(
                name: "upload_starts");

            migrationBuilder.DropColumn(
                name: "InspectionPending",
                table: "tracks");

            migrationBuilder.DropColumn(
                name: "PreviewBytes",
                table: "tracks");

            migrationBuilder.DropColumn(
                name: "PublishBlockedReason",
                table: "tracks");

            migrationBuilder.DropColumn(
                name: "RenditionBytes",
                table: "tracks");
        }
    }
}

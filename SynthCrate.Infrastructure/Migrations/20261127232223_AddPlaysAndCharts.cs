using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SynthCrate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaysAndCharts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "chart_snapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ChartType = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    GenreId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    PeriodType = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    IsCurrent = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    ComputedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chart_snapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_chart_snapshots_genres_GenreId",
                        column: x => x.GenreId,
                        principalTable: "genres",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "play_events",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    TrackId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ListenerUserId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    DeviceHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IpPrefixHash = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PepperVersion = table.Column<int>(type: "int", nullable: false),
                    UaClass = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Source = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsAuthenticated = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    ListenedMs = table.Column<int>(type: "int", nullable: false),
                    TrackDurationMsAtPlay = table.Column<int>(type: "int", nullable: true),
                    IssuedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ClientEventId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ExclusionReason = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ProcessedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_play_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_play_events_tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "play_exclusion_daily_aggregates",
                columns: table => new
                {
                    TrackId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Count = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_play_exclusion_daily_aggregates", x => new { x.TrackId, x.Date, x.Reason });
                    table.ForeignKey(
                        name: "FK_play_exclusion_daily_aggregates_tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "staff_picks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    TrackId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    AddedByUserId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    AddedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_staff_picks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_staff_picks_tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "track_play_daily_aggregates",
                columns: table => new
                {
                    TrackId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    QualifiedPlays = table.Column<int>(type: "int", nullable: false),
                    ChartEligiblePlays = table.Column<int>(type: "int", nullable: false),
                    DistinctChartEligibleListeners = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_track_play_daily_aggregates", x => new { x.TrackId, x.Date });
                    table.ForeignKey(
                        name: "FK_track_play_daily_aggregates_tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "chart_snapshot_entries",
                columns: table => new
                {
                    SnapshotId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Rank = table.Column<int>(type: "int", nullable: false),
                    TrackId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Score = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    ChartEligiblePlays = table.Column<int>(type: "int", nullable: false),
                    PreviousRank = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chart_snapshot_entries", x => new { x.SnapshotId, x.Rank });
                    table.ForeignKey(
                        name: "FK_chart_snapshot_entries_chart_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "chart_snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_chart_snapshot_entries_tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_chart_snapshot_entries_track_id",
                table: "chart_snapshot_entries",
                column: "TrackId");

            migrationBuilder.CreateIndex(
                name: "ix_chart_snapshots_chart_type_genre_id_is_current",
                table: "chart_snapshots",
                columns: new[] { "ChartType", "GenreId", "IsCurrent" });

            migrationBuilder.CreateIndex(
                name: "ix_chart_snapshots_chart_type_genre_id_period_start_version",
                table: "chart_snapshots",
                columns: new[] { "ChartType", "GenreId", "PeriodStart", "Version" });

            migrationBuilder.CreateIndex(
                name: "IX_chart_snapshots_GenreId",
                table: "chart_snapshots",
                column: "GenreId");

            migrationBuilder.CreateIndex(
                name: "ix_play_events_client_event_id_track_id",
                table: "play_events",
                columns: new[] { "ClientEventId", "TrackId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_play_events_device_hash_received_at",
                table: "play_events",
                columns: new[] { "DeviceHash", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "ix_play_events_ip_prefix_hash_received_at",
                table: "play_events",
                columns: new[] { "IpPrefixHash", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "ix_play_events_listener_user_id_received_at",
                table: "play_events",
                columns: new[] { "ListenerUserId", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "ix_play_events_processed_at",
                table: "play_events",
                column: "ProcessedAt");

            migrationBuilder.CreateIndex(
                name: "ix_play_events_track_id_received_at",
                table: "play_events",
                columns: new[] { "TrackId", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "ix_staff_picks_sort_order",
                table: "staff_picks",
                column: "SortOrder");

            migrationBuilder.CreateIndex(
                name: "ix_staff_picks_track_id",
                table: "staff_picks",
                column: "TrackId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_track_play_daily_aggregates_date",
                table: "track_play_daily_aggregates",
                column: "Date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "chart_snapshot_entries");

            migrationBuilder.DropTable(
                name: "play_events");

            migrationBuilder.DropTable(
                name: "play_exclusion_daily_aggregates");

            migrationBuilder.DropTable(
                name: "staff_picks");

            migrationBuilder.DropTable(
                name: "track_play_daily_aggregates");

            migrationBuilder.DropTable(
                name: "chart_snapshots");
        }
    }
}

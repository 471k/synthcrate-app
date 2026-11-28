using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SynthCrate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackProvenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_generators",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Slug = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsActive = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_generators", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "attestation_wordings",
                columns: table => new
                {
                    Version = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsPlaceholder = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    EffectiveFrom = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attestation_wordings", x => x.Version);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "track_provenance_history",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    TrackId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    GeneratorId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    GeneratorVersion = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    OtherGeneratorName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    VocalsMode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    HumanEditing = table.Column<int>(type: "int", nullable: false),
                    DisclosureText = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AttestationVersion = table.Column<int>(type: "int", nullable: false),
                    AttestedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    AttestedByUserId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    RecordedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_track_provenance_history", x => x.Id);
                    table.ForeignKey(
                        name: "FK_track_provenance_history_tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "track_provenances",
                columns: table => new
                {
                    TrackId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    GeneratorId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    GeneratorVersion = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    OtherGeneratorName = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    VocalsMode = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    HumanEditing = table.Column<int>(type: "int", nullable: false),
                    DisclosureText = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AttestationVersion = table.Column<int>(type: "int", nullable: false),
                    AttestedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    AttestedByUserId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    AiClassification = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_track_provenances", x => x.TrackId);
                    table.ForeignKey(
                        name: "FK_track_provenances_ai_generators_GeneratorId",
                        column: x => x.GeneratorId,
                        principalTable: "ai_generators",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_track_provenances_attestation_wordings_AttestationVersion",
                        column: x => x.AttestationVersion,
                        principalTable: "attestation_wordings",
                        principalColumn: "Version",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_track_provenances_tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "ai_generators",
                columns: new[] { "Id", "IsActive", "Name", "Slug", "SortOrder" },
                values: new object[,]
                {
                    { new Guid("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a01"), true, "Suno", "suno", 10 },
                    { new Guid("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a02"), true, "Udio", "udio", 20 },
                    { new Guid("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a03"), true, "Eleven Music (ElevenLabs)", "eleven-music", 30 },
                    { new Guid("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a04"), true, "Mureka", "mureka", 40 },
                    { new Guid("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a05"), true, "AIVA", "aiva", 50 },
                    { new Guid("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8a06"), true, "Soundraw", "soundraw", 60 },
                    { new Guid("7d0f3c4e-2a61-4c55-9a0e-5b1d6c2e8aff"), true, "Other", "other", 1000 }
                });

            migrationBuilder.InsertData(
                table: "attestation_wordings",
                columns: new[] { "Version", "EffectiveFrom", "IsPlaceholder", "Text" },
                values: new object[] { 0, new DateTime(2026, 11, 27, 0, 0, 0, 0, DateTimeKind.Utc), true, "[PLACEHOLDER: Legal wording pending] I confirm this track does not impersonate a real artist." });

            migrationBuilder.CreateIndex(
                name: "ix_ai_generators_is_active_sort_order",
                table: "ai_generators",
                columns: new[] { "IsActive", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "ix_ai_generators_slug",
                table: "ai_generators",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_track_provenance_history_track_id_recorded_at",
                table: "track_provenance_history",
                columns: new[] { "TrackId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "ix_track_provenances_attestation_version",
                table: "track_provenances",
                column: "AttestationVersion");

            migrationBuilder.CreateIndex(
                name: "ix_track_provenances_generator_id",
                table: "track_provenances",
                column: "GeneratorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "track_provenance_history");

            migrationBuilder.DropTable(
                name: "track_provenances");

            migrationBuilder.DropTable(
                name: "ai_generators");

            migrationBuilder.DropTable(
                name: "attestation_wordings");
        }
    }
}

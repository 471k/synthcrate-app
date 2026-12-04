using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SynthCrate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProvenanceParts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CompositionOrigin",
                table: "track_provenances",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "CompositionToolName",
                table: "track_provenances",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "DownloadChannel",
                table: "track_provenances",
                type: "varchar(20)",
                maxLength: 20,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "GeneratorPlan",
                table: "track_provenances",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "InstrumentationOrigin",
                table: "track_provenances",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "InstrumentationToolName",
                table: "track_provenances",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "LyricsOrigin",
                table: "track_provenances",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "LyricsToolName",
                table: "track_provenances",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "PostProductionOrigin",
                table: "track_provenances",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "PostProductionToolName",
                table: "track_provenances",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "VocalsOrigin",
                table: "track_provenances",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "VocalsToolName",
                table: "track_provenances",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "CompositionOrigin",
                table: "track_provenance_history",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "CompositionToolName",
                table: "track_provenance_history",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "DownloadChannel",
                table: "track_provenance_history",
                type: "varchar(20)",
                maxLength: 20,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "GeneratorPlan",
                table: "track_provenance_history",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "InstrumentationOrigin",
                table: "track_provenance_history",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "InstrumentationToolName",
                table: "track_provenance_history",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "LyricsOrigin",
                table: "track_provenance_history",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "LyricsToolName",
                table: "track_provenance_history",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "PostProductionOrigin",
                table: "track_provenance_history",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "PostProductionToolName",
                table: "track_provenance_history",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "VocalsOrigin",
                table: "track_provenance_history",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "VocalsToolName",
                table: "track_provenance_history",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            // PV6 backfill (D31): every v1 row gets the parts its vocals mode and editing flags imply, so deriving the
            // v1 fields back (PV3) gives the same values. HumanEditing is a flags int: Edited = 1, Arranged = 2. Plans,
            // channels and tool names stay null: nobody declared them.
            foreach (string table in new[] { "track_provenances", "track_provenance_history" })
            {
                migrationBuilder.Sql($"""
                    UPDATE `{table}` SET
                        `CompositionOrigin` = CASE WHEN (`HumanEditing` & 2) <> 0 THEN 'AiAssisted' ELSE 'AiGenerated' END,
                        `LyricsOrigin` = CASE WHEN `VocalsMode` = 'Instrumental' THEN 'NotApplicable' ELSE 'AiGenerated' END,
                        `VocalsOrigin` = CASE `VocalsMode`
                            WHEN 'Instrumental' THEN 'NotApplicable'
                            WHEN 'HumanVocals' THEN 'Human'
                            WHEN 'MixedVocals' THEN 'AiAssisted'
                            ELSE 'AiGenerated' END,
                        `InstrumentationOrigin` = 'AiGenerated',
                        `PostProductionOrigin` = CASE WHEN (`HumanEditing` & 1) <> 0 THEN 'Human' ELSE 'AiGenerated' END;
                    """);
            }

            // PV4 / AS1 on current rows: Fully AI when the composition is AI-generated and the instruments and any vocals
            // are AI-generated or absent; AI-assisted otherwise.
            migrationBuilder.Sql("""
                UPDATE `track_provenances` SET `AiClassification` =
                    CASE WHEN `CompositionOrigin` = 'AiGenerated'
                          AND `InstrumentationOrigin` IN ('AiGenerated', 'NotApplicable')
                          AND `VocalsOrigin` IN ('AiGenerated', 'NotApplicable')
                    THEN 'FullyAi' ELSE 'AiAssisted' END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CompositionOrigin",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "CompositionToolName",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "DownloadChannel",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "GeneratorPlan",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "InstrumentationOrigin",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "InstrumentationToolName",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "LyricsOrigin",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "LyricsToolName",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "PostProductionOrigin",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "PostProductionToolName",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "VocalsOrigin",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "VocalsToolName",
                table: "track_provenances");

            migrationBuilder.DropColumn(
                name: "CompositionOrigin",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "CompositionToolName",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "DownloadChannel",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "GeneratorPlan",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "InstrumentationOrigin",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "InstrumentationToolName",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "LyricsOrigin",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "LyricsToolName",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "PostProductionOrigin",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "PostProductionToolName",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "VocalsOrigin",
                table: "track_provenance_history");

            migrationBuilder.DropColumn(
                name: "VocalsToolName",
                table: "track_provenance_history");
        }
    }
}

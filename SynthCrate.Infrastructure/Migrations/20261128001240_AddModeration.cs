using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SynthCrate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Risk-areas P5.1: the template's conduct reports are adapted in place, not dropped. The table is renamed
            // and reshaped; existing rows become CreatorProfile reports with reason Other, and Resolved becomes Actioned.
            migrationBuilder.DropIndex(name: "IX_conduct_reports_ArtistId", table: "conduct_reports");
            migrationBuilder.DropIndex(name: "IX_conduct_reports_Status", table: "conduct_reports");
            migrationBuilder.DropPrimaryKey(name: "PK_conduct_reports", table: "conduct_reports");
            migrationBuilder.RenameTable(name: "conduct_reports", newName: "content_reports");
            migrationBuilder.AddPrimaryKey(name: "PK_content_reports", table: "content_reports", column: "Id");

            migrationBuilder.RenameColumn(name: "ArtistId", table: "content_reports", newName: "TargetId");
            migrationBuilder.RenameColumn(name: "Reason", table: "content_reports", newName: "ExplanationText");
            migrationBuilder.RenameColumn(name: "ResolvedAt", table: "content_reports", newName: "ClosedAt");
            migrationBuilder.DropColumn(name: "AttachmentUrls", table: "content_reports");
            migrationBuilder.DropColumn(name: "Category", table: "content_reports");
            migrationBuilder.DropColumn(name: "ResolutionNote", table: "content_reports");

            migrationBuilder.AlterColumn<Guid>(
                name: "ReporterUserId", table: "content_reports", type: "char(36)", nullable: true, collation: "ascii_general_ci",
                oldClrType: typeof(Guid), oldType: "char(36)", oldCollation: "ascii_general_ci");
            migrationBuilder.AlterColumn<string>(
                name: "ReporterName", table: "content_reports", type: "varchar(200)", maxLength: 200, nullable: true,
                oldClrType: typeof(string), oldType: "varchar(200)", oldMaxLength: 200)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.Sql("UPDATE content_reports SET Status = 'Actioned' WHERE Status = 'Resolved';");
            migrationBuilder.AlterColumn<string>(
                name: "Status", table: "content_reports", type: "varchar(20)", maxLength: 20, nullable: false,
                oldClrType: typeof(string), oldType: "varchar(32)", oldMaxLength: 32)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "TargetType", table: "content_reports", type: "varchar(30)", maxLength: 30, nullable: false, defaultValue: "CreatorProfile")
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>(
                name: "Reason", table: "content_reports", type: "varchar(30)", maxLength: 30, nullable: false, defaultValue: "Other")
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>(
                name: "ReporterEmail", table: "content_reports", type: "varchar(320)", maxLength: 320, nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<bool>(
                name: "GoodFaithConfirmed", table: "content_reports", type: "tinyint(1)", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<string>(
                name: "ClaimedWorkUrl", table: "content_reports", type: "varchar(2000)", maxLength: 2000, nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>(
                name: "ImpersonatedPartyName", table: "content_reports", type: "varchar(200)", maxLength: 200, nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>(
                name: "Priority", table: "content_reports", type: "varchar(20)", maxLength: 20, nullable: false, defaultValue: "Normal")
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<Guid>(
                name: "AssignedAdminId", table: "content_reports", type: "char(36)", nullable: true, collation: "ascii_general_ci");
            migrationBuilder.AddColumn<string>(
                name: "SourceIpHash", table: "content_reports", type: "varchar(64)", maxLength: 64, nullable: false, defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>(
                name: "DeviceHash", table: "content_reports", type: "varchar(64)", maxLength: 64, nullable: false, defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<DateTime>(
                name: "ReporterNotifiedAt", table: "content_reports", type: "datetime(6)", nullable: true);

            migrationBuilder.CreateTable(
                name: "protected_names",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    NormalizedName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DisplayName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AddedByAdminId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    AddedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_protected_names", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "moderation_decisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ReportId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    TargetType = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TargetId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    CreatorArtistId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    Action = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    GroundCode = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FactsAndCircumstances = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    BasedOnNotice = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    AutomatedMeans = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    TerritorialScope = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    StatementOfReasonsSnapshot = table.Column<string>(type: "json", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RedressInfoText = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PreviousStatus = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CountsAsStrike = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    DecidedByAdminId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    DecidedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatorNotifiedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_moderation_decisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_moderation_decisions_content_reports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "content_reports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "moderation_notes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ReportId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    AdminId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Text = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_moderation_notes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_moderation_notes_content_reports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "content_reports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "moderation_appeals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    DecisionId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    AppealText = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AppealedByUserId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    AppealedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DecidedByAdminId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    DecidedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    OutcomeNote = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_moderation_appeals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_moderation_appeals_moderation_decisions_DecisionId",
                        column: x => x.DecisionId,
                        principalTable: "moderation_decisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_content_reports_assigned_admin_id",
                table: "content_reports",
                column: "AssignedAdminId");

            migrationBuilder.CreateIndex(
                name: "ix_content_reports_device_hash_status",
                table: "content_reports",
                columns: new[] { "DeviceHash", "Status" });

            migrationBuilder.CreateIndex(
                name: "ix_content_reports_reporter_user_id_status",
                table: "content_reports",
                columns: new[] { "ReporterUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "ix_content_reports_status_priority_created_at",
                table: "content_reports",
                columns: new[] { "Status", "Priority", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "ix_content_reports_target_type_target_id",
                table: "content_reports",
                columns: new[] { "TargetType", "TargetId" });

            migrationBuilder.CreateIndex(
                name: "ix_moderation_appeals_decision_id",
                table: "moderation_appeals",
                column: "DecisionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_moderation_appeals_status_appealed_at",
                table: "moderation_appeals",
                columns: new[] { "Status", "AppealedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_moderation_decisions_ReportId",
                table: "moderation_decisions",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_decisions_target_type_target_id_decided_at",
                table: "moderation_decisions",
                columns: new[] { "TargetType", "TargetId", "DecidedAt" });

            migrationBuilder.CreateIndex(
                name: "ix_moderation_notes_report_id_created_at",
                table: "moderation_notes",
                columns: new[] { "ReportId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "ix_protected_names_normalized_name",
                table: "protected_names",
                column: "NormalizedName",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "moderation_appeals");

            migrationBuilder.DropTable(
                name: "moderation_notes");

            migrationBuilder.DropTable(
                name: "protected_names");

            migrationBuilder.DropTable(
                name: "moderation_decisions");

            migrationBuilder.DropIndex(name: "ix_content_reports_assigned_admin_id", table: "content_reports");
            migrationBuilder.DropIndex(name: "ix_content_reports_device_hash_status", table: "content_reports");
            migrationBuilder.DropIndex(name: "ix_content_reports_reporter_user_id_status", table: "content_reports");
            migrationBuilder.DropIndex(name: "ix_content_reports_status_priority_created_at", table: "content_reports");
            migrationBuilder.DropIndex(name: "ix_content_reports_target_type_target_id", table: "content_reports");
            // Reverse of the in-place adaptation: back to the template's shape (moderation-only fields are lost).
            migrationBuilder.DropColumn(name: "TargetType", table: "content_reports");
            migrationBuilder.DropColumn(name: "Reason", table: "content_reports");
            migrationBuilder.DropColumn(name: "ReporterEmail", table: "content_reports");
            migrationBuilder.DropColumn(name: "GoodFaithConfirmed", table: "content_reports");
            migrationBuilder.DropColumn(name: "ClaimedWorkUrl", table: "content_reports");
            migrationBuilder.DropColumn(name: "ImpersonatedPartyName", table: "content_reports");
            migrationBuilder.DropColumn(name: "Priority", table: "content_reports");
            migrationBuilder.DropColumn(name: "AssignedAdminId", table: "content_reports");
            migrationBuilder.DropColumn(name: "SourceIpHash", table: "content_reports");
            migrationBuilder.DropColumn(name: "DeviceHash", table: "content_reports");
            migrationBuilder.DropColumn(name: "ReporterNotifiedAt", table: "content_reports");
            migrationBuilder.Sql("UPDATE content_reports SET Status = 'Resolved' WHERE Status = 'Actioned';");
            migrationBuilder.Sql("UPDATE content_reports SET Status = 'Open' WHERE Status = 'Triaged';");
            migrationBuilder.Sql("DELETE FROM content_reports WHERE ReporterUserId IS NULL;");
            migrationBuilder.Sql("UPDATE content_reports SET ReporterName = '' WHERE ReporterName IS NULL;");
            migrationBuilder.AlterColumn<string>(
                name: "Status", table: "content_reports", type: "varchar(32)", maxLength: 32, nullable: false,
                oldClrType: typeof(string), oldType: "varchar(20)", oldMaxLength: 20)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AlterColumn<string>(
                name: "ReporterName", table: "content_reports", type: "varchar(200)", maxLength: 200, nullable: false,
                oldClrType: typeof(string), oldType: "varchar(200)", oldMaxLength: 200, oldNullable: true)
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AlterColumn<Guid>(
                name: "ReporterUserId", table: "content_reports", type: "char(36)", nullable: false, collation: "ascii_general_ci",
                oldClrType: typeof(Guid), oldType: "char(36)", oldNullable: true, oldCollation: "ascii_general_ci");
            migrationBuilder.AddColumn<string>(
                name: "ResolutionNote", table: "content_reports", type: "varchar(2000)", maxLength: 2000, nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>(
                name: "Category", table: "content_reports", type: "varchar(32)", maxLength: 32, nullable: false, defaultValue: "Other")
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>(
                name: "AttachmentUrls", table: "content_reports", type: "json", nullable: false, defaultValueSql: "(JSON_ARRAY())")
                .Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.RenameColumn(name: "ClosedAt", table: "content_reports", newName: "ResolvedAt");
            migrationBuilder.RenameColumn(name: "ExplanationText", table: "content_reports", newName: "Reason");
            migrationBuilder.RenameColumn(name: "TargetId", table: "content_reports", newName: "ArtistId");
            migrationBuilder.DropPrimaryKey(name: "PK_content_reports", table: "content_reports");
            migrationBuilder.RenameTable(name: "content_reports", newName: "conduct_reports");
            migrationBuilder.AddPrimaryKey(name: "PK_conduct_reports", table: "conduct_reports", column: "Id");
            migrationBuilder.CreateIndex(name: "IX_conduct_reports_ArtistId", table: "conduct_reports", column: "ArtistId");
            migrationBuilder.CreateIndex(name: "IX_conduct_reports_Status", table: "conduct_reports", column: "Status");
        }
    }
}

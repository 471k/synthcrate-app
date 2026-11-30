using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SynthCrate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RemoveTemplatePortfolioAndReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reviews");

            migrationBuilder.DropTable(
                name: "saved_portfolio_images");

            migrationBuilder.DropTable(
                name: "portfolio_images");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "portfolio_images",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ArtistId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Category = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ImageUrl = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Style = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_portfolio_images", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portfolio_images_artists_ArtistId",
                        column: x => x.ArtistId,
                        principalTable: "artists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "reviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ArtistId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    AuthorName = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AuthorUserId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Body = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    OwnerResponse = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    OwnerResponseAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    PortfolioImageId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    Rating = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_reviews_portfolio_images_PortfolioImageId",
                        column: x => x.PortfolioImageId,
                        principalTable: "portfolio_images",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "saved_portfolio_images",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    PortfolioImageId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    SavedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_saved_portfolio_images", x => x.Id);
                    table.ForeignKey(
                        name: "FK_saved_portfolio_images_portfolio_images_PortfolioImageId",
                        column: x => x.PortfolioImageId,
                        principalTable: "portfolio_images",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_portfolio_images_artist_id",
                table: "portfolio_images",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_reviews_ArtistId",
                table: "reviews",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_reviews_AuthorUserId_ArtistId",
                table: "reviews",
                columns: new[] { "AuthorUserId", "ArtistId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reviews_AuthorUserId_PortfolioImageId",
                table: "reviews",
                columns: new[] { "AuthorUserId", "PortfolioImageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reviews_PortfolioImageId",
                table: "reviews",
                column: "PortfolioImageId");

            migrationBuilder.CreateIndex(
                name: "IX_saved_portfolio_images_PortfolioImageId",
                table: "saved_portfolio_images",
                column: "PortfolioImageId");

            migrationBuilder.CreateIndex(
                name: "IX_saved_portfolio_images_UserId_PortfolioImageId",
                table: "saved_portfolio_images",
                columns: new[] { "UserId", "PortfolioImageId" },
                unique: true);
        }
    }
}

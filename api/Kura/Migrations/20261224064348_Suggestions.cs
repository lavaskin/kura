using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class Suggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "LookUpAutomatically",
                table: "library_settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "LookUpFrom",
                table: "library_settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "danbooru_lookup",
                columns: table => new
                {
                    ImageId = table.Column<int>(type: "INTEGER", nullable: false),
                    DateLookedUp = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PostId = table.Column<int>(type: "INTEGER", nullable: true),
                    Source = table.Column<string>(type: "TEXT", nullable: true),
                    Rating = table.Column<int>(type: "INTEGER", nullable: false),
                    RatingDismissed = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_danbooru_lookup", x => x.ImageId);
                    table.ForeignKey(
                        name: "FK_danbooru_lookup_image_ImageId",
                        column: x => x.ImageId,
                        principalTable: "image",
                        principalColumn: "ImageId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "suggested_tag",
                columns: table => new
                {
                    SuggestedTagId = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Category = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suggested_tag", x => x.SuggestedTagId);
                });

            migrationBuilder.CreateTable(
                name: "suggestion",
                columns: table => new
                {
                    ImageId = table.Column<int>(type: "INTEGER", nullable: false),
                    SuggestedTagId = table.Column<int>(type: "INTEGER", nullable: false),
                    Dismissed = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suggestion", x => new { x.ImageId, x.SuggestedTagId });
                    table.ForeignKey(
                        name: "FK_suggestion_image_ImageId",
                        column: x => x.ImageId,
                        principalTable: "image",
                        principalColumn: "ImageId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_suggestion_suggested_tag_SuggestedTagId",
                        column: x => x.SuggestedTagId,
                        principalTable: "suggested_tag",
                        principalColumn: "SuggestedTagId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_suggested_tag_Name",
                table: "suggested_tag",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_suggestion_SuggestedTagId",
                table: "suggestion",
                column: "SuggestedTagId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "danbooru_lookup");

            migrationBuilder.DropTable(
                name: "suggestion");

            migrationBuilder.DropTable(
                name: "suggested_tag");

            migrationBuilder.DropColumn(
                name: "LookUpAutomatically",
                table: "library_settings");

            migrationBuilder.DropColumn(
                name: "LookUpFrom",
                table: "library_settings");
        }
    }
}

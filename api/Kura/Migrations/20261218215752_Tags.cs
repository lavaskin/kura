using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class Tags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Rating",
                table: "image",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "tag",
                columns: table => new
                {
                    TagId = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Category = table.Column<int>(type: "INTEGER", nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: false),
                    DateAdded = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tag", x => x.TagId);
                });

            migrationBuilder.CreateTable(
                name: "image_tag",
                columns: table => new
                {
                    ImageId = table.Column<int>(type: "INTEGER", nullable: false),
                    TagId = table.Column<int>(type: "INTEGER", nullable: false),
                    Source = table.Column<int>(type: "INTEGER", nullable: true),
                    Implied = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_image_tag", x => new { x.ImageId, x.TagId });
                    table.ForeignKey(
                        name: "FK_image_tag_image_ImageId",
                        column: x => x.ImageId,
                        principalTable: "image",
                        principalColumn: "ImageId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_image_tag_tag_TagId",
                        column: x => x.TagId,
                        principalTable: "tag",
                        principalColumn: "TagId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tag_alias",
                columns: table => new
                {
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    TagId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tag_alias", x => x.Name);
                    table.ForeignKey(
                        name: "FK_tag_alias_tag_TagId",
                        column: x => x.TagId,
                        principalTable: "tag",
                        principalColumn: "TagId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tag_implication",
                columns: table => new
                {
                    TagId = table.Column<int>(type: "INTEGER", nullable: false),
                    ImpliedTagId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tag_implication", x => new { x.TagId, x.ImpliedTagId });
                    table.ForeignKey(
                        name: "FK_tag_implication_tag_ImpliedTagId",
                        column: x => x.ImpliedTagId,
                        principalTable: "tag",
                        principalColumn: "TagId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_tag_implication_tag_TagId",
                        column: x => x.TagId,
                        principalTable: "tag",
                        principalColumn: "TagId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_image_tag_TagId",
                table: "image_tag",
                column: "TagId");

            migrationBuilder.CreateIndex(
                name: "IX_tag_Name",
                table: "tag",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tag_alias_TagId",
                table: "tag_alias",
                column: "TagId");

            migrationBuilder.CreateIndex(
                name: "IX_tag_implication_ImpliedTagId",
                table: "tag_implication",
                column: "ImpliedTagId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "image_tag");

            migrationBuilder.DropTable(
                name: "tag_alias");

            migrationBuilder.DropTable(
                name: "tag_implication");

            migrationBuilder.DropTable(
                name: "tag");

            migrationBuilder.DropColumn(
                name: "Rating",
                table: "image");
        }
    }
}

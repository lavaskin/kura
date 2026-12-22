using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class Additions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "addition",
                columns: table => new
                {
                    AdditionId = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Folder = table.Column<string>(type: "TEXT", nullable: false),
                    Archive = table.Column<bool>(type: "INTEGER", nullable: false),
                    DateStarted = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_addition", x => x.AdditionId);
                });

            migrationBuilder.CreateTable(
                name: "added_file",
                columns: table => new
                {
                    Sha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    AdditionId = table.Column<int>(type: "INTEGER", nullable: false),
                    Path = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_added_file", x => x.Sha256);
                    table.ForeignKey(
                        name: "FK_added_file_addition_AdditionId",
                        column: x => x.AdditionId,
                        principalTable: "addition",
                        principalColumn: "AdditionId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "addition_tag",
                columns: table => new
                {
                    AdditionId = table.Column<int>(type: "INTEGER", nullable: false),
                    TagId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_addition_tag", x => new { x.AdditionId, x.TagId });
                    table.ForeignKey(
                        name: "FK_addition_tag_addition_AdditionId",
                        column: x => x.AdditionId,
                        principalTable: "addition",
                        principalColumn: "AdditionId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_addition_tag_tag_TagId",
                        column: x => x.TagId,
                        principalTable: "tag",
                        principalColumn: "TagId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_added_file_AdditionId",
                table: "added_file",
                column: "AdditionId");

            migrationBuilder.CreateIndex(
                name: "IX_added_file_Path",
                table: "added_file",
                column: "Path");

            migrationBuilder.CreateIndex(
                name: "IX_addition_Folder",
                table: "addition",
                column: "Folder");

            migrationBuilder.CreateIndex(
                name: "IX_addition_tag_TagId",
                table: "addition_tag",
                column: "TagId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "added_file");

            migrationBuilder.DropTable(
                name: "addition_tag");

            migrationBuilder.DropTable(
                name: "addition");
        }
    }
}

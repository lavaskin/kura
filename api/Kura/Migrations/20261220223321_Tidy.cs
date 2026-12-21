using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class Tidy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "KeepSorted",
                table: "library_settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastImportAt",
                table: "library_settings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastTidyAt",
                table: "library_settings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "tidy_folder",
                columns: table => new
                {
                    Path = table.Column<string>(type: "TEXT", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tidy_folder", x => x.Path);
                });

            migrationBuilder.CreateTable(
                name: "tidy_move",
                columns: table => new
                {
                    TidyMoveId = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FileId = table.Column<int>(type: "INTEGER", nullable: false),
                    From = table.Column<string>(type: "TEXT", nullable: false),
                    To = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tidy_move", x => x.TidyMoveId);
                    table.ForeignKey(
                        name: "FK_tidy_move_file_FileId",
                        column: x => x.FileId,
                        principalTable: "file",
                        principalColumn: "FileId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tidy_move_FileId",
                table: "tidy_move",
                column: "FileId");

            migrationBuilder.Sql(
                """
                UPDATE library_settings SET LastImportAt = CURRENT_TIMESTAMP
                WHERE EXISTS (SELECT 1 FROM import_choice) OR EXISTS (SELECT 1 FROM image WHERE Archived = 1);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tidy_folder");

            migrationBuilder.DropTable(
                name: "tidy_move");

            migrationBuilder.DropColumn(
                name: "KeepSorted",
                table: "library_settings");

            migrationBuilder.DropColumn(
                name: "LastImportAt",
                table: "library_settings");

            migrationBuilder.DropColumn(
                name: "LastTidyAt",
                table: "library_settings");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class LastImport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastImportAt",
                table: "library_settings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE library_settings SET LastImportAt = CURRENT_TIMESTAMP
                WHERE EXISTS (SELECT 1 FROM import_choice) OR EXISTS (SELECT 1 FROM image WHERE Archived = 1);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastImportAt",
                table: "library_settings");
        }
    }
}

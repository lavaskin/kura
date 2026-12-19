using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class FolderLevels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NestedLevels",
                table: "library_settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "FolderLevel",
                table: "category",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE category SET FolderLevel = CASE Name WHEN 'series' THEN 1 ELSE 2 END
                WHERE Name IN ('series', 'character')
                    AND (SELECT COUNT(*) FROM category WHERE Name IN ('series', 'character')) = 2;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NestedLevels",
                table: "library_settings");

            migrationBuilder.DropColumn(
                name: "FolderLevel",
                table: "category");
        }
    }
}

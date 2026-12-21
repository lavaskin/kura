using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class FallbackCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FallbackCategoryId",
                table: "library_settings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_library_settings_FallbackCategoryId",
                table: "library_settings",
                column: "FallbackCategoryId");

            migrationBuilder.AddForeignKey(
                name: "FK_library_settings_category_FallbackCategoryId",
                table: "library_settings",
                column: "FallbackCategoryId",
                principalTable: "category",
                principalColumn: "CategoryId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_library_settings_category_FallbackCategoryId",
                table: "library_settings");

            migrationBuilder.DropIndex(
                name: "IX_library_settings_FallbackCategoryId",
                table: "library_settings");

            migrationBuilder.DropColumn(
                name: "FallbackCategoryId",
                table: "library_settings");
        }
    }
}

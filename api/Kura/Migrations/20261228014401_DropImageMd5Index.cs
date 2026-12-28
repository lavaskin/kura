using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class DropImageMd5Index : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_image_Md5",
                table: "image");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_image_Md5",
                table: "image",
                column: "Md5");
        }
    }
}

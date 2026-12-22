using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class Sets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ImageSetId",
                table: "image",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SetPosition",
                table: "image",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "image_set",
                columns: table => new
                {
                    ImageSetId = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_image_set", x => x.ImageSetId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_image_ImageSetId_SetPosition",
                table: "image",
                columns: new[] { "ImageSetId", "SetPosition" });

            migrationBuilder.AddForeignKey(
                name: "FK_image_image_set_ImageSetId",
                table: "image",
                column: "ImageSetId",
                principalTable: "image_set",
                principalColumn: "ImageSetId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_image_image_set_ImageSetId",
                table: "image");

            migrationBuilder.DropTable(
                name: "image_set");

            migrationBuilder.DropIndex(
                name: "IX_image_ImageSetId_SetPosition",
                table: "image");

            migrationBuilder.DropColumn(
                name: "ImageSetId",
                table: "image");

            migrationBuilder.DropColumn(
                name: "SetPosition",
                table: "image");
        }
    }
}

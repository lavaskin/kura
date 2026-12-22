using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class AdditionSets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FirstImageId",
                table: "addition",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ImageSetId",
                table: "addition",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MakeSet",
                table: "addition",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SetMade",
                table: "addition",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_addition_FirstImageId",
                table: "addition",
                column: "FirstImageId");

            migrationBuilder.CreateIndex(
                name: "IX_addition_ImageSetId",
                table: "addition",
                column: "ImageSetId");

            migrationBuilder.AddForeignKey(
                name: "FK_addition_image_FirstImageId",
                table: "addition",
                column: "FirstImageId",
                principalTable: "image",
                principalColumn: "ImageId",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_addition_image_set_ImageSetId",
                table: "addition",
                column: "ImageSetId",
                principalTable: "image_set",
                principalColumn: "ImageSetId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_addition_image_FirstImageId",
                table: "addition");

            migrationBuilder.DropForeignKey(
                name: "FK_addition_image_set_ImageSetId",
                table: "addition");

            migrationBuilder.DropIndex(
                name: "IX_addition_FirstImageId",
                table: "addition");

            migrationBuilder.DropIndex(
                name: "IX_addition_ImageSetId",
                table: "addition");

            migrationBuilder.DropColumn(
                name: "FirstImageId",
                table: "addition");

            migrationBuilder.DropColumn(
                name: "ImageSetId",
                table: "addition");

            migrationBuilder.DropColumn(
                name: "MakeSet",
                table: "addition");

            migrationBuilder.DropColumn(
                name: "SetMade",
                table: "addition");
        }
    }
}

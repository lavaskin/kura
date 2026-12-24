using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class SimilarImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SimilarAlike",
                table: "library_settings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 75);

            migrationBuilder.AddColumn<byte[]>(
                name: "PerceptualHash",
                table: "image",
                type: "BLOB",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SimilarChecked",
                table: "image",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "not_duplicate",
                columns: table => new
                {
                    Sha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    OtherSha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_not_duplicate", x => new { x.Sha256, x.OtherSha256 });
                });

            migrationBuilder.CreateTable(
                name: "similar_pair",
                columns: table => new
                {
                    ImageId = table.Column<int>(type: "INTEGER", nullable: false),
                    OtherImageId = table.Column<int>(type: "INTEGER", nullable: false),
                    Distance = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_similar_pair", x => new { x.ImageId, x.OtherImageId });
                    table.ForeignKey(
                        name: "FK_similar_pair_image_ImageId",
                        column: x => x.ImageId,
                        principalTable: "image",
                        principalColumn: "ImageId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_similar_pair_image_OtherImageId",
                        column: x => x.OtherImageId,
                        principalTable: "image",
                        principalColumn: "ImageId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_similar_pair_OtherImageId",
                table: "similar_pair",
                column: "OtherImageId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "not_duplicate");

            migrationBuilder.DropTable(
                name: "similar_pair");

            migrationBuilder.DropColumn(
                name: "SimilarAlike",
                table: "library_settings");

            migrationBuilder.DropColumn(
                name: "PerceptualHash",
                table: "image");

            migrationBuilder.DropColumn(
                name: "SimilarChecked",
                table: "image");
        }
    }
}

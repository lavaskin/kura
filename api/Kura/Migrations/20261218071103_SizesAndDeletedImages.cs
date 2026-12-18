using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class SizesAndDeletedImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DeletedBefore",
                table: "image",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "Size",
                table: "image",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.Sql(
                """
                UPDATE image SET Size = COALESCE(
                    (SELECT file.Size FROM file WHERE file.ImageId = image.ImageId ORDER BY file.Missing, file.FileId LIMIT 1),
                    0);
                """);

            migrationBuilder.CreateTable(
                name: "deleted_image",
                columns: table => new
                {
                    Sha256 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    DateDeleted = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_deleted_image", x => x.Sha256);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "deleted_image");

            migrationBuilder.DropColumn(
                name: "DeletedBefore",
                table: "image");

            migrationBuilder.DropColumn(
                name: "Size",
                table: "image");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class ImageSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "image",
                type: "TEXT",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE image SET Source = (SELECT trim(l.Source) FROM danbooru_lookup l WHERE l.ImageId = image.ImageId)
                WHERE ImageId IN (
                    SELECT ImageId FROM danbooru_lookup
                    WHERE (trim(Source) LIKE 'http://_%' OR trim(Source) LIKE 'https://_%') AND length(trim(Source)) <= 2000);
                """);

            migrationBuilder.Sql("ALTER TABLE danbooru_lookup DROP COLUMN Source;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "danbooru_lookup",
                type: "TEXT",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE danbooru_lookup SET Source = (SELECT i.Source FROM image i WHERE i.ImageId = danbooru_lookup.ImageId);
                """);

            migrationBuilder.DropColumn(
                name: "Source",
                table: "image");
        }
    }
}

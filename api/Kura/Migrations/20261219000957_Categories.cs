using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kura.Migrations
{
    /// <inheritdoc />
    public partial class Categories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Category",
                table: "tag",
                newName: "CategoryId");

            migrationBuilder.CreateTable(
                name: "category",
                columns: table => new
                {
                    CategoryId = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Colour = table.Column<int>(type: "INTEGER", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_category", x => x.CategoryId);
                });

            migrationBuilder.CreateTable(
                name: "category_prefix",
                columns: table => new
                {
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    CategoryId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_category_prefix", x => x.Name);
                    table.ForeignKey(
                        name: "FK_category_prefix_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "category",
                        principalColumn: "CategoryId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "category",
                columns: ["CategoryId", "Name", "Colour", "Position"],
                values: new object[,]
                {
                    { 1, "artist", 1, 0 },
                    { 2, "series", 9, 1 },
                    { 3, "character", 4, 2 },
                    { 4, "general", 7, 3 },
                    { 5, "meta", 2, 4 },
                });

            migrationBuilder.InsertData(
                table: "category_prefix",
                columns: ["Name", "CategoryId"],
                values: new object[,]
                {
                    { "art", 1 },
                    { "copyright", 2 },
                    { "copy", 2 },
                    { "char", 3 },
                    { "gen", 4 },
                });

            migrationBuilder.CreateTable(
                name: "library_settings",
                columns: table => new
                {
                    LibrarySettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    Ratings = table.Column<bool>(type: "INTEGER", nullable: false),
                    DefaultCategoryId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_library_settings", x => x.LibrarySettingsId);
                    table.ForeignKey(
                        name: "FK_library_settings_category_DefaultCategoryId",
                        column: x => x.DefaultCategoryId,
                        principalTable: "category",
                        principalColumn: "CategoryId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "library_settings",
                columns: ["LibrarySettingsId", "Ratings", "DefaultCategoryId"],
                values: new object[] { 1, true, 4 });

            migrationBuilder.CreateIndex(
                name: "IX_tag_CategoryId",
                table: "tag",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_category_Name",
                table: "category",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_category_prefix_CategoryId",
                table: "category_prefix",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_library_settings_DefaultCategoryId",
                table: "library_settings",
                column: "DefaultCategoryId");

            migrationBuilder.AddForeignKey(
                name: "FK_tag_category_CategoryId",
                table: "tag",
                column: "CategoryId",
                principalTable: "category",
                principalColumn: "CategoryId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("PRAGMA foreign_keys = 0;", suppressTransaction: true);

            migrationBuilder.Sql("UPDATE tag SET CategoryId = 4 WHERE CategoryId NOT BETWEEN 1 AND 5;");

            migrationBuilder.DropForeignKey(
                name: "FK_tag_category_CategoryId",
                table: "tag");

            migrationBuilder.DropIndex(
                name: "IX_tag_CategoryId",
                table: "tag");

            migrationBuilder.RenameColumn(
                name: "CategoryId",
                table: "tag",
                newName: "Category");

            migrationBuilder.DropTable(
                name: "category_prefix");

            migrationBuilder.DropTable(
                name: "library_settings");

            migrationBuilder.DropTable(
                name: "category");
        }
    }
}

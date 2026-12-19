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

            migrationBuilder.CreateTable(
                name: "import_choice",
                columns: table => new
                {
                    ImportChoiceId = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Key = table.Column<string>(type: "TEXT", nullable: false),
                    Same = table.Column<bool>(type: "INTEGER", nullable: false),
                    Ratings = table.Column<int>(type: "INTEGER", nullable: false),
                    Inbox = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_choice", x => x.ImportChoiceId);
                });

            migrationBuilder.CreateTable(
                name: "import_choice_tag",
                columns: table => new
                {
                    ImportChoiceId = table.Column<int>(type: "INTEGER", nullable: false),
                    TagId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_choice_tag", x => new { x.ImportChoiceId, x.TagId });
                    table.ForeignKey(
                        name: "FK_import_choice_tag_import_choice_ImportChoiceId",
                        column: x => x.ImportChoiceId,
                        principalTable: "import_choice",
                        principalColumn: "ImportChoiceId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_import_choice_tag_tag_TagId",
                        column: x => x.TagId,
                        principalTable: "tag",
                        principalColumn: "TagId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_import_choice_Kind_Key",
                table: "import_choice",
                columns: new[] { "Kind", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_import_choice_tag_TagId",
                table: "import_choice_tag",
                column: "TagId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "import_choice_tag");

            migrationBuilder.DropTable(
                name: "import_choice");

            migrationBuilder.DropColumn(
                name: "NestedLevels",
                table: "library_settings");

            migrationBuilder.DropColumn(
                name: "FolderLevel",
                table: "category");
        }
    }
}

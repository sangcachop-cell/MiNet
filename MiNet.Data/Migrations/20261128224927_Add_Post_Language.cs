using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiNet.Migrations
{
    /// <inheritdoc />
    public partial class Add_Post_Language : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Language",
                table: "Posts",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            // Backfill repo-share posts that already carry a GitHub language, so the feed filter has
            // something to show right after the upgrade. Values follow MiNet.Data.Helpers.PostLanguage.
            migrationBuilder.Sql(@"
UPDATE p
SET p.Language = CASE LOWER(LTRIM(RTRIM(r.Language)))
        WHEN 'c#' THEN 'csharp'
        WHEN 'javascript' THEN 'javascript'
        WHEN 'typescript' THEN 'typescript'
        WHEN 'python' THEN 'python'
        WHEN 'jupyter notebook' THEN 'python'
        WHEN 'rust' THEN 'rust'
        WHEN 'go' THEN 'go'
        WHEN 'java' THEN 'java'
        WHEN 'php' THEN 'php'
        WHEN 'ruby' THEN 'ruby'
        WHEN 'c++' THEN 'cpp'
        WHEN 'c' THEN 'c'
        WHEN 'kotlin' THEN 'kotlin'
        WHEN 'swift' THEN 'swift'
        WHEN 'shell' THEN 'bash'
        WHEN 'html' THEN 'xml'
        WHEN 'css' THEN 'css'
        WHEN 'dart' THEN 'dart'
        WHEN 'sql' THEN 'sql'
    END
FROM Posts p
INNER JOIN PostRepoShares r ON r.PostId = p.Id
WHERE p.Language IS NULL
  AND r.Language IS NOT NULL
  AND LOWER(LTRIM(RTRIM(r.Language))) IN ('c#','javascript','typescript','python','jupyter notebook',
        'rust','go','java','php','ruby','c++','c','kotlin','swift','shell','html','css','dart','sql');
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Language",
                table: "Posts");
        }
    }
}

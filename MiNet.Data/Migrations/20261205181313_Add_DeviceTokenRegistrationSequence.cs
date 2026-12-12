using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiNet.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_DeviceTokenRegistrationSequence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "RegistrationSequence",
                table: "DeviceTokens",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "DeviceTokenRegistrationFences",
                columns: table => new
                {
                    TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    RegistrationSequence = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_DeviceTokenRegistrationFences", x => x.TokenHash));

            migrationBuilder.Sql(@"
INSERT INTO [DeviceTokenRegistrationFences] ([TokenHash], [RegistrationSequence])
SELECT CONVERT(nvarchar(64), HASHBYTES('SHA2_256', CONVERT(varbinary(max), [Token])), 2), [RegistrationSequence]
FROM [DeviceTokens];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "DeviceTokenRegistrationFences");
            migrationBuilder.DropColumn(name: "RegistrationSequence", table: "DeviceTokens");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiNet.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_Performance_Indexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FriendRequests_ReceiverId",
                table: "FriendRequests");

            migrationBuilder.DropIndex(
                name: "IX_FriendRequests_SenderId",
                table: "FriendRequests");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "FriendRequests",
                type: "nvarchar(450)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)");

            migrationBuilder.CreateIndex(
                name: "IX_Users_GitHubLogin",
                table: "Users",
                column: "GitHubLogin",
                filter: "[GitHubLogin] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Stories_IsDeleted_DateCreated",
                table: "Stories",
                columns: new[] { "IsDeleted", "DateCreated" });

            migrationBuilder.CreateIndex(
                name: "IX_Posts_IsDeleted_IsPrivate_DateCreated_Id",
                table: "Posts",
                columns: new[] { "IsDeleted", "IsPrivate", "DateCreated", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Posts_Language_IsDeleted_IsPrivate",
                table: "Posts",
                columns: new[] { "Language", "IsDeleted", "IsPrivate" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_DateCreated_Id",
                table: "Notifications",
                columns: new[] { "UserId", "DateCreated", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_IsRead",
                table: "Notifications",
                columns: new[] { "UserId", "IsRead" });

            migrationBuilder.CreateIndex(
                name: "IX_FriendRequests_ReceiverId_Status",
                table: "FriendRequests",
                columns: new[] { "ReceiverId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FriendRequests_SenderId_Status",
                table: "FriendRequests",
                columns: new[] { "SenderId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_GitHubLogin",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Stories_IsDeleted_DateCreated",
                table: "Stories");

            migrationBuilder.DropIndex(
                name: "IX_Posts_IsDeleted_IsPrivate_DateCreated_Id",
                table: "Posts");

            migrationBuilder.DropIndex(
                name: "IX_Posts_Language_IsDeleted_IsPrivate",
                table: "Posts");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId_DateCreated_Id",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId_IsRead",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_FriendRequests_ReceiverId_Status",
                table: "FriendRequests");

            migrationBuilder.DropIndex(
                name: "IX_FriendRequests_SenderId_Status",
                table: "FriendRequests");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "FriendRequests",
                type: "nvarchar(max)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            migrationBuilder.CreateIndex(
                name: "IX_FriendRequests_ReceiverId",
                table: "FriendRequests",
                column: "ReceiverId");

            migrationBuilder.CreateIndex(
                name: "IX_FriendRequests_SenderId",
                table: "FriendRequests",
                column: "SenderId");
        }
    }
}

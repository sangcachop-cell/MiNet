using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiNet.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_P1_Chat_And_User_CreatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Messages_ConversationId",
                table: "Messages");

            migrationBuilder.DropIndex(
                name: "IX_ConversationMembers_ConversationId",
                table: "ConversationMembers");

            migrationBuilder.DropIndex(
                name: "IX_ConversationMembers_UserId",
                table: "ConversationMembers");

            migrationBuilder.AddColumn<DateTime>(
                name: "DateCreated",
                table: "Users",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DateEdited",
                table: "Messages",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "Messages",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "Conversations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsMuted",
                table: "ConversationMembers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastReadAt",
                table: "ConversationMembers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LastReadMessageId",
                table: "ConversationMembers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Role",
                table: "ConversationMembers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Member");

            // Keep the earliest membership; legacy duplicates carry no read or role state.
            migrationBuilder.Sql("""
                WITH RankedMemberships AS
                (
                    SELECT Id, ROW_NUMBER() OVER
                        (PARTITION BY ConversationId, UserId ORDER BY JoinedDate, Id) AS Position
                    FROM ConversationMembers
                )
                DELETE FROM RankedMemberships WHERE Position > 1;

                WITH RankedOwners AS
                (
                    SELECT cm.Id, ROW_NUMBER() OVER
                    (
                        PARTITION BY cm.ConversationId
                        ORDER BY CASE WHEN u.IsDeleted = 0 AND
                            (u.LockoutEnd IS NULL OR u.LockoutEnd <= SYSDATETIMEOFFSET())
                            THEN 0 ELSE 1 END, cm.JoinedDate, cm.Id
                    ) AS Position
                    FROM ConversationMembers cm
                    INNER JOIN Conversations c ON c.Id = cm.ConversationId AND c.IsGroup = 1
                    INNER JOIN Users u ON u.Id = cm.UserId
                )
                UPDATE cm SET Role = N'Owner'
                FROM ConversationMembers cm
                INNER JOIN RankedOwners ranked ON ranked.Id = cm.Id AND ranked.Position = 1;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Users_DateCreated",
                table: "Users",
                column: "DateCreated");

            migrationBuilder.CreateIndex(
                name: "IX_Messages_ConversationId_Id",
                table: "Messages",
                columns: new[] { "ConversationId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMembers_ConversationId_UserId",
                table: "ConversationMembers",
                columns: new[] { "ConversationId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMembers_UserId_ConversationId",
                table: "ConversationMembers",
                columns: new[] { "UserId", "ConversationId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_DateCreated",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Messages_ConversationId_Id",
                table: "Messages");

            migrationBuilder.DropIndex(
                name: "IX_ConversationMembers_ConversationId_UserId",
                table: "ConversationMembers");

            migrationBuilder.DropIndex(
                name: "IX_ConversationMembers_UserId_ConversationId",
                table: "ConversationMembers");

            migrationBuilder.DropColumn(
                name: "DateCreated",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "DateEdited",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "IsMuted",
                table: "ConversationMembers");

            migrationBuilder.DropColumn(
                name: "LastReadAt",
                table: "ConversationMembers");

            migrationBuilder.DropColumn(
                name: "LastReadMessageId",
                table: "ConversationMembers");

            migrationBuilder.DropColumn(
                name: "Role",
                table: "ConversationMembers");

            migrationBuilder.CreateIndex(
                name: "IX_Messages_ConversationId",
                table: "Messages",
                column: "ConversationId");

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMembers_ConversationId",
                table: "ConversationMembers",
                column: "ConversationId");

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMembers_UserId",
                table: "ConversationMembers",
                column: "UserId");
        }
    }
}

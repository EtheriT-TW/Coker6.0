using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EtheriT.Coker.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddAssistantChatHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AssistantChatConversations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WebsiteId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    TranscriptJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConcurrencyToken = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActiveRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActiveUntilUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistantChatConversations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssistantChatConversations_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistantChatConversations_Websites_WebsiteId",
                        column: x => x.WebsiteId,
                        principalTable: "Websites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 41L,
                column: "memo",
                value: "啟用後，本站公開頁面將禁止搜尋引擎收錄；網站地圖仍依內容本身的顯示與單頁收錄設定產生。訪客仍可透過網址瀏覽，既有搜尋結果不會立即消失。各語系子站需分別設定。");

            migrationBuilder.CreateIndex(
                name: "IX_AssistantChatConversations_ExpiresAtUtc",
                table: "AssistantChatConversations",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_AssistantChatConversations_UserId",
                table: "AssistantChatConversations",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistantChatConversations_WebsiteId_UserId_UpdatedAtUtc",
                table: "AssistantChatConversations",
                columns: new[] { "WebsiteId", "UserId", "UpdatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AssistantChatConversations");

            migrationBuilder.UpdateData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 41L,
                column: "memo",
                value: "啟用後，本站公開頁面將禁止搜尋引擎收錄，並從網站地圖移除；訪客仍可透過網址瀏覽，既有搜尋結果不會立即消失。各語系子站需分別設定。");
        }
    }
}

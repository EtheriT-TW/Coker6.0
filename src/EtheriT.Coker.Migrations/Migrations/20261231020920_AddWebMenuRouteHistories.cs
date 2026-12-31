using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace EtheriT.Coker.Migrations
{
    /// <inheritdoc />
    public partial class AddWebMenuRouteHistories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WebMenuRouteHistories",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FK_WebsiteId = table.Column<long>(type: "bigint", nullable: false),
                    FK_WebMenuId = table.Column<long>(type: "bigint", nullable: false),
                    RouterName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETDATE()"),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: false),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebMenuRouteHistories", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "StoreSetGroup",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DeleterUserId", "DeletionTime", "Description", "Image", "LastModificationTime", "LastModifierUserId", "Title" },
                values: new object[] { 12L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, null, null, "填寫本站在其他平台的官方帳號，讓搜尋引擎確認是同一個品牌", "", null, null, "官方社群" });

            migrationBuilder.InsertData(
                table: "StoreSet",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DefaultValue", "DeleterUserId", "DeletionTime", "FK_StoreSetGroupId", "LastModificationTime", "LastModifierUserId", "Level", "jobID", "key", "maxlength", "memo", "name", "pattern", "type" },
                values: new object[,]
                {
                    { 48L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P001", "SocialFacebook", 255, "例如 https://www.facebook.com/粉專名稱", "Facebook", "", 1 },
                    { 49L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P002", "SocialInstagram", 255, "例如 https://www.instagram.com/帳號", "Instagram", "", 1 },
                    { 50L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P003", "SocialYouTube", 255, "例如 https://www.youtube.com/@頻道", "YouTube", "", 1 },
                    { 51L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P004", "SocialLine", 255, "例如 https://lin.ee/邀請碼", "LINE 官方帳號", "", 1 },
                    { 52L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P005", "SocialX", 255, "例如 https://x.com/帳號", "X（Twitter）", "", 1 },
                    { 53L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P006", "SocialTikTok", 255, "例如 https://www.tiktok.com/@帳號", "TikTok", "", 1 },
                    { 54L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P007", "SocialThreads", 255, "例如 https://www.threads.net/@帳號", "Threads", "", 1 },
                    { 55L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P008", "SocialLinkedIn", 255, "例如 https://www.linkedin.com/company/公司", "LinkedIn", "", 1 },
                    { 56L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P009", "SocialOtherName", 30, "例如 小紅書", "其他平台名稱", "", 1 },
                    { 57L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P010", "SocialOther", 255, "例如 https://平台網址/帳號", "其他平台網址", "", 1 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebMenuRouteHistories_FK_WebMenuId",
                table: "WebMenuRouteHistories",
                column: "FK_WebMenuId");

            migrationBuilder.CreateIndex(
                name: "IX_WebMenuRouteHistories_FK_WebsiteId_RouterName",
                table: "WebMenuRouteHistories",
                columns: new[] { "FK_WebsiteId", "RouterName" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebMenuRouteHistories");

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 48L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 49L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 50L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 51L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 52L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 53L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 54L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 55L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 56L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 57L);

            migrationBuilder.DeleteData(
                table: "StoreSetGroup",
                keyColumn: "Id",
                keyValue: 12L);
        }
    }
}

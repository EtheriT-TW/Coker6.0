using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace EtheriT.Coker.Migrations
{
    /// <inheritdoc />
    public partial class AddCookieNotice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "StoreSetGroup",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DeleterUserId", "DeletionTime", "Description", "Image", "LastModificationTime", "LastModifierUserId", "Title" },
                values: new object[] { 11L, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Local), 1L, null, null, "設定前台是否顯示 Cookie 同意提醒", "", null, null, "Cookie 提醒" });

            migrationBuilder.InsertData(
                table: "StoreSet",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DefaultValue", "DeleterUserId", "DeletionTime", "FK_StoreSetGroupId", "LastModificationTime", "LastModifierUserId", "Level", "jobID", "key", "maxlength", "memo", "name", "pattern", "type" },
                values: new object[] { 43L, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Local), 1L, "Auto", null, null, 11L, null, null, null, "S004", "CookieNotice", 10, "自動：網站有會員、購物或 Google 追蹤碼時顯示。可購物的網站一律顯示，因為訪客需同意後才能加入購物車。", "顯示方式", "", 3 });

            migrationBuilder.InsertData(
                table: "StoreSetItems",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DeleterUserId", "DeletionTime", "FK_StoreSetId", "IsDefault", "Key", "LastModificationTime", "LastModifierUserId", "Level", "Value" },
                values: new object[,]
                {
                    { 39L, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Local), 1L, null, null, 43L, true, "Auto", null, null, null, "自動" },
                    { 40L, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Local), 1L, null, null, 43L, false, "Always", null, null, null, "一律顯示" },
                    { 41L, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Local), 1L, null, null, 43L, false, "Never", null, null, null, "不顯示" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "StoreSetItems",
                keyColumn: "Id",
                keyValue: 39L);

            migrationBuilder.DeleteData(
                table: "StoreSetItems",
                keyColumn: "Id",
                keyValue: 40L);

            migrationBuilder.DeleteData(
                table: "StoreSetItems",
                keyColumn: "Id",
                keyValue: 41L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 43L);

            migrationBuilder.DeleteData(
                table: "StoreSetGroup",
                keyColumn: "Id",
                keyValue: 11L);
        }
    }
}

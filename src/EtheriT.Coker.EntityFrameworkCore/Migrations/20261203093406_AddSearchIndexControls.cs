using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EtheriT.Coker.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddSearchIndexControls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NoIndex",
                table: "WebMenus",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.InsertData(
                table: "StoreSetGroup",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DeleterUserId", "DeletionTime", "Description", "Image", "LastModificationTime", "LastModifierUserId", "Title" },
                values: new object[] { 10L, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Local), 1L, null, null, "管理本站頁面的搜尋引擎收錄設定", "", null, null, "搜尋引擎收錄" });

            migrationBuilder.InsertData(
                table: "StoreSet",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DefaultValue", "DeleterUserId", "DeletionTime", "FK_StoreSetGroupId", "LastModificationTime", "LastModifierUserId", "Level", "jobID", "key", "maxlength", "memo", "name", "pattern", "type" },
                values: new object[] { 41L, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Local), 1L, "false", null, null, 10L, null, null, null, "S000", "SiteNoIndex", 5, "啟用後，本站公開頁面將禁止搜尋引擎收錄，並從網站地圖移除；訪客仍可透過網址瀏覽，既有搜尋結果不會立即消失。各語系子站需分別設定。", "禁止全站搜尋收錄", "", 4 });

            migrationBuilder.InsertData(
                table: "StoreSetItems",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DeleterUserId", "DeletionTime", "FK_StoreSetId", "IsDefault", "Key", "LastModificationTime", "LastModifierUserId", "Level", "Value" },
                values: new object[] { 37L, new DateTime(2026, 12, 3, 0, 0, 0, 0, DateTimeKind.Local), 1L, null, null, 41L, false, "true", null, null, null, "禁止全站搜尋收錄" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "StoreSetItems",
                keyColumn: "Id",
                keyValue: 37L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 41L);

            migrationBuilder.DeleteData(
                table: "StoreSetGroup",
                keyColumn: "Id",
                keyValue: 10L);

            migrationBuilder.DropColumn(
                name: "NoIndex",
                table: "WebMenus");
        }
    }
}

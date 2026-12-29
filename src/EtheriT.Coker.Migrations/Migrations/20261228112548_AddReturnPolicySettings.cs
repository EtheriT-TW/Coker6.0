using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace EtheriT.Coker.Migrations
{
    /// <inheritdoc />
    public partial class AddReturnPolicySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "StoreSet",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DefaultValue", "DeleterUserId", "DeletionTime", "FK_StoreSetGroupId", "LastModificationTime", "LastModifierUserId", "Level", "jobID", "key", "maxlength", "memo", "name", "pattern", "type" },
                values: new object[,]
                {
                    { 44L, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 2L, null, null, null, "R001", "ReturnPolicyUrl", 255, "退換貨說明頁的網址或站內路徑（例如 /網站代號/shopping_note），提供給搜尋引擎與不可退貨提示連結使用。", "退貨說明頁連結", "", 1 },
                    { 45L, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 2L, null, null, null, "R002", "ReturnDays", 3, "收到商品後幾天內可退貨，台灣網路購物法定至少 7 天。填寫後，搜尋引擎可在商品結果顯示退貨資訊；未填則不提供。", "退貨期限（天）", "", 8 },
                    { 46L, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 2L, null, null, null, "R003", "NoReturnTag", 200, "選擇標籤（例如：非瑕疵不退換），掛了這些標籤的商品會標示為不接受退貨，並在商品頁顯示提示。依法拆封後不適用鑑賞期的商品（如個人衛生用品）須在購買前告知。", "不可退貨標籤", "", 1 },
                    { 47L, new DateTime(2026, 12, 28, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 2L, null, null, null, "R004", "NoReturnNotice", 100, "掛了不可退貨標籤的商品，商品頁會顯示這段提示。未填時顯示「此商品非瑕疵恕不接受退換貨。」", "不可退貨提示文字", "", 1 }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 44L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 45L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 46L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 47L);
        }
    }
}

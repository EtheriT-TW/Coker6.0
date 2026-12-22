using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EtheriT.Coker.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderShippedDateAndAutoComplete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ShippedDate",
                table: "Order_Headers",
                type: "datetime2",
                nullable: true);

            migrationBuilder.InsertData(
                table: "StoreSet",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DefaultValue", "DeleterUserId", "DeletionTime", "FK_StoreSetGroupId", "LastModificationTime", "LastModifierUserId", "Level", "jobID", "key", "maxlength", "memo", "name", "pattern", "type" },
                values: new object[] { 42L, new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Local), 1L, "false", null, null, 2L, null, null, null, "M001", "OrderAutoComplete", 5, "啟用後，訂單改為已出貨滿 14 天仍未改狀態時，系統會在半夜自動改為已完成並發放回饋紅利，不寄送通知信。", "出貨後自動完成訂單", "", 4 });

            migrationBuilder.InsertData(
                table: "StoreSetItems",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DeleterUserId", "DeletionTime", "FK_StoreSetId", "IsDefault", "Key", "LastModificationTime", "LastModifierUserId", "Level", "Value" },
                values: new object[] { 38L, new DateTime(2026, 12, 22, 0, 0, 0, 0, DateTimeKind.Local), 1L, null, null, 42L, false, "true", null, null, null, "已出貨滿 14 天自動完成" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "StoreSetItems",
                keyColumn: "Id",
                keyValue: 38L);

            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 42L);

            migrationBuilder.DropColumn(
                name: "ShippedDate",
                table: "Order_Headers");
        }
    }
}

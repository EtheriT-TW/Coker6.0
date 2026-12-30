using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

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
                values: new object[] { 48L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P001", "SocialProfiles", 2000, "一行一個網址，例如 https://www.facebook.com/粉專名稱", "官方社群連結", "", 2 });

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
                table: "StoreSetGroup",
                keyColumn: "Id",
                keyValue: 12L);
        }
    }
}

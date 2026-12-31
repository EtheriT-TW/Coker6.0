using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EtheriT.Coker.Migrations
{
    /// <inheritdoc />
    public partial class AddUserGuideRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 57L);

            migrationBuilder.CreateTable(
                name: "UserGuideRecords",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FK_UserId = table.Column<long>(type: "bigint", nullable: false),
                    GuideKey = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RemindTime = table.Column<DateTime>(type: "datetime2", nullable: true),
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
                    table.PrimaryKey("PK_UserGuideRecords", x => x.Id);
                });

            migrationBuilder.UpdateData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 56L,
                columns: new[] { "key", "maxlength", "memo", "name", "type" },
                values: new object[] { "SocialOthers", 4000, "多筆平台名稱與網址（JSON）", "其他平台", 2 });

            migrationBuilder.CreateIndex(
                name: "IX_UserGuideRecords_FK_UserId_GuideKey",
                table: "UserGuideRecords",
                columns: new[] { "FK_UserId", "GuideKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserGuideRecords");

            migrationBuilder.UpdateData(
                table: "StoreSet",
                keyColumn: "Id",
                keyValue: 56L,
                columns: new[] { "key", "maxlength", "memo", "name", "type" },
                values: new object[] { "SocialOtherName", 30, "例如 小紅書", "其他平台名稱", 1 });

            migrationBuilder.InsertData(
                table: "StoreSet",
                columns: new[] { "Id", "CreationTime", "CreatorUserId", "DefaultValue", "DeleterUserId", "DeletionTime", "FK_StoreSetGroupId", "LastModificationTime", "LastModifierUserId", "Level", "jobID", "key", "maxlength", "memo", "name", "pattern", "type" },
                values: new object[] { 57L, new DateTime(2026, 12, 30, 0, 0, 0, 0, DateTimeKind.Local), 1L, "", null, null, 12L, null, null, null, "P010", "SocialOther", 255, "例如 https://平台網址/帳號", "其他平台網址", "", 1 });
        }
    }
}

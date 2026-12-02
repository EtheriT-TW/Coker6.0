using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EtheriT.Coker.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class HideArticleImportPurposes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "ComponentPurposes",
                keyColumn: "Id",
                keyValue: 3L,
                column: "Visible",
                value: false);

            migrationBuilder.UpdateData(
                table: "ComponentPurposes",
                keyColumn: "Id",
                keyValue: 4L,
                column: "Visible",
                value: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "ComponentPurposes",
                keyColumn: "Id",
                keyValue: 3L,
                column: "Visible",
                value: true);

            migrationBuilder.UpdateData(
                table: "ComponentPurposes",
                keyColumn: "Id",
                keyValue: 4L,
                column: "Visible",
                value: true);
        }
    }
}

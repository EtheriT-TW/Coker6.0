
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EtheriT.Coker.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddAiModelPriceVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AiModelPriceVersion",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FK_WebsiteId = table.Column<long>(type: "bigint", nullable: true),
                    OverrideRemoved = table.Column<bool>(type: "bit", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Input = table.Column<decimal>(type: "decimal(19,8)", precision: 19, scale: 8, nullable: false),
                    Output = table.Column<decimal>(type: "decimal(19,8)", precision: 19, scale: 8, nullable: false),
                    CacheRead = table.Column<decimal>(type: "decimal(19,8)", precision: 19, scale: 8, nullable: false),
                    CacheWrite = table.Column<decimal>(type: "decimal(19,8)", precision: 19, scale: 8, nullable: false),
                    SourceUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    EffectiveAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FetchedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastVerifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiModelPriceVersion", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AiModelPriceVersion_Websites_FK_WebsiteId",
                        column: x => x.FK_WebsiteId,
                        principalTable: "Websites",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiModelPriceVersion_FK_WebsiteId_Provider_Model_EffectiveAtUtc",
                table: "AiModelPriceVersion",
                columns: new[] { "FK_WebsiteId", "Provider", "Model", "EffectiveAtUtc" },
                unique: true,
                filter: "[FK_WebsiteId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AiModelPriceVersion_Provider_Model_EffectiveAtUtc",
                table: "AiModelPriceVersion",
                columns: new[] { "Provider", "Model", "EffectiveAtUtc" },
                unique: true,
                filter: "[FK_WebsiteId] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiModelPriceVersion");
        }
    }
}

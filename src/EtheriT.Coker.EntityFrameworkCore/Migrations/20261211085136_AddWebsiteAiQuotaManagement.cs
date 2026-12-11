using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EtheriT.Coker.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddWebsiteAiQuotaManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "AiQuotaPausedBatchId",
                table: "BackgroundTasks",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AiQuotaResumeQueuedAtUtc",
                table: "BackgroundTasks",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiQuotaSiteCrawlCheckpoint",
                table: "BackgroundTasks",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WebsiteAiModelPrice",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FK_WebsiteId = table.Column<long>(type: "bigint", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Input = table.Column<decimal>(type: "decimal(19,8)", precision: 19, scale: 8, nullable: false),
                    Output = table.Column<decimal>(type: "decimal(19,8)", precision: 19, scale: 8, nullable: false),
                    CacheRead = table.Column<decimal>(type: "decimal(19,8)", precision: 19, scale: 8, nullable: false),
                    CacheWrite = table.Column<decimal>(type: "decimal(19,8)", precision: 19, scale: 8, nullable: false),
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
                    table.PrimaryKey("PK_WebsiteAiModelPrice", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebsiteAiModelPrice_Websites_FK_WebsiteId",
                        column: x => x.FK_WebsiteId,
                        principalTable: "Websites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WebsiteAiQuotaNotification",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FK_WebsiteId = table.Column<long>(type: "bigint", nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SentAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RetryAfterUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebsiteAiQuotaNotification", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebsiteAiQuotaNotification_Websites_FK_WebsiteId",
                        column: x => x.FK_WebsiteId,
                        principalTable: "Websites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WebsiteAiQuotaState",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FK_WebsiteId = table.Column<long>(type: "bigint", nullable: false),
                    Balance = table.Column<decimal>(type: "decimal(19,8)", precision: 19, scale: 8, nullable: true),
                    WarningThreshold = table.Column<decimal>(type: "decimal(19,8)", precision: 19, scale: 8, nullable: true),
                    CalibratedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CalibrationAccount = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    EstimateInvalid = table.Column<bool>(type: "bit", nullable: false),
                    SuspensionReason = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    SuspendedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NextProbeAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    WarnedForCalibrationUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Version = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                    table.PrimaryKey("PK_WebsiteAiQuotaState", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebsiteAiQuotaState_Websites_FK_WebsiteId",
                        column: x => x.FK_WebsiteId,
                        principalTable: "Websites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteAiModelPrice_FK_WebsiteId_Provider_Model",
                table: "WebsiteAiModelPrice",
                columns: new[] { "FK_WebsiteId", "Provider", "Model" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteAiQuotaNotification_FK_WebsiteId",
                table: "WebsiteAiQuotaNotification",
                column: "FK_WebsiteId");

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteAiQuotaNotification_SentAtUtc_RetryAfterUtc",
                table: "WebsiteAiQuotaNotification",
                columns: new[] { "SentAtUtc", "RetryAfterUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteAiQuotaState_FK_WebsiteId",
                table: "WebsiteAiQuotaState",
                column: "FK_WebsiteId",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteAiQuotaState_SuspendedAtUtc",
                table: "WebsiteAiQuotaState",
                column: "SuspendedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WebsiteAiModelPrice");

            migrationBuilder.DropTable(
                name: "WebsiteAiQuotaNotification");

            migrationBuilder.DropTable(
                name: "WebsiteAiQuotaState");

            migrationBuilder.DropColumn(
                name: "AiQuotaPausedBatchId",
                table: "BackgroundTasks");

            migrationBuilder.DropColumn(
                name: "AiQuotaResumeQueuedAtUtc",
                table: "BackgroundTasks");

            migrationBuilder.DropColumn(
                name: "AiQuotaSiteCrawlCheckpoint",
                table: "BackgroundTasks");
        }
    }
}

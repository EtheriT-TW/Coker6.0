using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EtheriT.Coker.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class AddAssistantProductOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AssistantProductOperations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WebsiteId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    State = table.Column<string>(type: "varchar(24)", unicode: false, maxLength: 24, nullable: false),
                    DataJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PhotosJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    UploadedJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PreviewRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovedRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PreviewText = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Currency = table.Column<string>(type: "varchar(12)", unicode: false, maxLength: 12, nullable: false),
                    SettingsHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    PreviewExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ProductId = table.Column<long>(type: "bigint", nullable: true),
                    CanvasSaved = table.Column<bool>(type: "bit", nullable: false),
                    LastRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastReply = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistantProductOperations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssistantProductOperations_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssistantProductOperations_Websites_WebsiteId",
                        column: x => x.WebsiteId,
                        principalTable: "Websites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AssistantProductOperations_ConversationId_WebsiteId_UserId_CreatedAtUtc",
                table: "AssistantProductOperations",
                columns: new[] { "ConversationId", "WebsiteId", "UserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AssistantProductOperations_UserId",
                table: "AssistantProductOperations",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AssistantProductOperations_WebsiteId_ProductId",
                table: "AssistantProductOperations",
                columns: new[] { "WebsiteId", "ProductId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AssistantProductOperations");
        }
    }
}

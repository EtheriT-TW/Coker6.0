using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EtheriT.Coker.EntityFrameworkCore.Migrations
{
    /// <inheritdoc />
    public partial class ReconcileSecurityFindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SecurityCve",
                table: "SystemAnnouncements",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecurityFingerprint",
                table: "SystemAnnouncements",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CloseReason",
                table: "SecurityFindings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClosedAtUtc",
                table: "SecurityFindings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EvaluatedAtUtc",
                table: "SecurityFindings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FixKnowledgeBases",
                table: "SecurityFindings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FixedVersions",
                table: "SecurityFindings",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsClosed",
                table: "SecurityFindings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotificationEligible",
                table: "SecurityFindings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "SecurityFindingEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FindingId = table.Column<long>(type: "bigint", nullable: false),
                    ScanId = table.Column<long>(type: "bigint", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsClosed = table.Column<bool>(type: "bit", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityFindingEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SecurityFindingEvents_SecurityFindings_FindingId",
                        column: x => x.FindingId,
                        principalTable: "SecurityFindings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SecurityFindingEvents_FindingId_AtUtc",
                table: "SecurityFindingEvents",
                columns: new[] { "FindingId", "AtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SecurityFindingEvents");

            migrationBuilder.DropColumn(
                name: "SecurityCve",
                table: "SystemAnnouncements");

            migrationBuilder.DropColumn(
                name: "SecurityFingerprint",
                table: "SystemAnnouncements");

            migrationBuilder.DropColumn(
                name: "CloseReason",
                table: "SecurityFindings");

            migrationBuilder.DropColumn(
                name: "ClosedAtUtc",
                table: "SecurityFindings");

            migrationBuilder.DropColumn(
                name: "EvaluatedAtUtc",
                table: "SecurityFindings");

            migrationBuilder.DropColumn(
                name: "FixKnowledgeBases",
                table: "SecurityFindings");

            migrationBuilder.DropColumn(
                name: "FixedVersions",
                table: "SecurityFindings");

            migrationBuilder.DropColumn(
                name: "IsClosed",
                table: "SecurityFindings");

            migrationBuilder.DropColumn(
                name: "NotificationEligible",
                table: "SecurityFindings");
        }
    }
}

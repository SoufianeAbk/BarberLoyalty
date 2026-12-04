using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberLoyalty.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261204174912_AddLoyaltyCard : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Name",
            table: "AspNetUsers",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateTable(
            name: "PointAdjustments",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                CustomerId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Kind = table.Column<int>(type: "int", nullable: false),
                Value = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PointAdjustments", x => x.Id);
                table.ForeignKey(
                    name: "FK_PointAdjustments_AspNetUsers_CustomerId",
                    column: x => x.CustomerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "VisitTokens",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Code = table.Column<string>(type: "nvarchar(26)", maxLength: 26, nullable: false),
                BackupCode = table.Column<string>(type: "nvarchar(6)", maxLength: 6, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UsedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VisitTokens", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Visits",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                CustomerId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                VisitedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Day = table.Column<DateOnly>(type: "date", nullable: false),
                VisitTokenId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Visits", x => x.Id);
                table.ForeignKey(
                    name: "FK_Visits_AspNetUsers_CustomerId",
                    column: x => x.CustomerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Visits_VisitTokens_VisitTokenId",
                    column: x => x.VisitTokenId,
                    principalTable: "VisitTokens",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PointAdjustments_CustomerId",
            table: "PointAdjustments",
            column: "CustomerId");

        migrationBuilder.CreateIndex(
            name: "IX_Visits_CustomerId_Day",
            table: "Visits",
            columns: new[] { "CustomerId", "Day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Visits_VisitTokenId",
            table: "Visits",
            column: "VisitTokenId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_VisitTokens_BackupCode",
            table: "VisitTokens",
            column: "BackupCode");

        migrationBuilder.CreateIndex(
            name: "IX_VisitTokens_Code",
            table: "VisitTokens",
            column: "Code",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PointAdjustments");

        migrationBuilder.DropTable(
            name: "Visits");

        migrationBuilder.DropTable(
            name: "VisitTokens");

        migrationBuilder.DropColumn(
            name: "Name",
            table: "AspNetUsers");
    }
}

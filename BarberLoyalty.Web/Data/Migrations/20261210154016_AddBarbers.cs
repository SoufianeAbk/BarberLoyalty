using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberLoyalty.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261210154016_AddBarbers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Appointments_ShopId_Day_StartsAt",
            table: "Appointments");

        migrationBuilder.AddColumn<int>(
            name: "BarberId",
            table: "Appointments",
            type: "int",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Barbers",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ShopId = table.Column<int>(type: "int", nullable: false),
                Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                DaysOff = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Barbers", x => x.Id);
                table.UniqueConstraint("AK_Barbers_ShopId_Id", x => new { x.ShopId, x.Id });
                table.ForeignKey(
                    name: "FK_Barbers_Shops_ShopId",
                    column: x => x.ShopId,
                    principalTable: "Shops",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "BarberLeaves",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ShopId = table.Column<int>(type: "int", nullable: false),
                BarberId = table.Column<int>(type: "int", nullable: false),
                FirstDay = table.Column<DateOnly>(type: "date", nullable: false),
                LastDay = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BarberLeaves", x => x.Id);
                table.ForeignKey(
                    name: "FK_BarberLeaves_Barbers_ShopId_BarberId",
                    columns: x => new { x.ShopId, x.BarberId },
                    principalTable: "Barbers",
                    principalColumns: new[] { "ShopId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_BarberLeaves_Shops_ShopId",
                    column: x => x.ShopId,
                    principalTable: "Shops",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Appointments_ShopId_BarberId",
            table: "Appointments",
            columns: new[] { "ShopId", "BarberId" });

        migrationBuilder.CreateIndex(
            name: "IX_Appointments_ShopId_CustomerId_Day_StartsAt",
            table: "Appointments",
            columns: new[] { "ShopId", "CustomerId", "Day", "StartsAt" },
            unique: true,
            filter: "[CustomerId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Appointments_ShopId_Day_StartsAt_BarberId",
            table: "Appointments",
            columns: new[] { "ShopId", "Day", "StartsAt", "BarberId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BarberLeaves_ShopId_BarberId",
            table: "BarberLeaves",
            columns: new[] { "ShopId", "BarberId" });

        migrationBuilder.CreateIndex(
            name: "IX_Barbers_ShopId_Name",
            table: "Barbers",
            columns: new[] { "ShopId", "Name" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_Appointments_Barbers_ShopId_BarberId",
            table: "Appointments",
            columns: new[] { "ShopId", "BarberId" },
            principalTable: "Barbers",
            principalColumns: new[] { "ShopId", "Id" },
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Appointments_Barbers_ShopId_BarberId",
            table: "Appointments");

        migrationBuilder.DropTable(
            name: "BarberLeaves");

        migrationBuilder.DropTable(
            name: "Barbers");

        migrationBuilder.DropIndex(
            name: "IX_Appointments_ShopId_BarberId",
            table: "Appointments");

        migrationBuilder.DropIndex(
            name: "IX_Appointments_ShopId_CustomerId_Day_StartsAt",
            table: "Appointments");

        migrationBuilder.DropIndex(
            name: "IX_Appointments_ShopId_Day_StartsAt_BarberId",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "BarberId",
            table: "Appointments");

        migrationBuilder.CreateIndex(
            name: "IX_Appointments_ShopId_Day_StartsAt",
            table: "Appointments",
            columns: new[] { "ShopId", "Day", "StartsAt" },
            unique: true);
    }
}

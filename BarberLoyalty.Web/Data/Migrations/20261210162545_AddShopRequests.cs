using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberLoyalty.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261210162545_AddShopRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Address",
            table: "Shops",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "Phone",
            table: "Shops",
            type: "nvarchar(30)",
            maxLength: 30,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ShopRequests",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                AccountId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Address = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                Language = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ShopRequests", x => x.Id);
                table.ForeignKey(
                    name: "FK_ShopRequests_AspNetUsers_AccountId",
                    column: x => x.AccountId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ShopRequests_AccountId",
            table: "ShopRequests",
            column: "AccountId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ShopRequests");

        migrationBuilder.DropColumn(
            name: "Address",
            table: "Shops");

        migrationBuilder.DropColumn(
            name: "Phone",
            table: "Shops");
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberLoyalty.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261222155228_AddPriceList : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PriceListItems",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ShopId = table.Column<int>(type: "int", nullable: false),
                Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                Price = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PriceListItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_PriceListItems_Shops_ShopId",
                    column: x => x.ShopId,
                    principalTable: "Shops",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PriceListItems_ShopId_Name",
            table: "PriceListItems",
            columns: new[] { "ShopId", "Name" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PriceListItems");
    }
}

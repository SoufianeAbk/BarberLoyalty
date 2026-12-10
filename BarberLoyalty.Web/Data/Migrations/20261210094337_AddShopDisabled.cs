using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberLoyalty.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261210094337_AddShopDisabled : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "DisabledAt",
            table: "Shops",
            type: "datetimeoffset",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DisabledAt",
            table: "Shops");
    }
}

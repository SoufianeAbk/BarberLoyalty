using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberLoyalty.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261209190849_AddShops : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Shops",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                ContactEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                PointsNeeded = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Shops", x => x.Id);
            });

        // The shop that the app started with: everything that is there so far belongs to it. It
        // gets its name and its barber from the settings when the app starts (see FirstShopSetup).
        migrationBuilder.Sql(
            """
            SET IDENTITY_INSERT [Shops] ON;
            INSERT INTO [Shops] ([Id], [Name], [ContactEmail], [PointsNeeded], [CreatedAt])
            VALUES (1, N'Shop 1', NULL, 7, SYSDATETIMEOFFSET());
            SET IDENTITY_INSERT [Shops] OFF;
            """);

        migrationBuilder.CreateTable(
            name: "ShopAdmins",
            columns: table => new
            {
                ShopId = table.Column<int>(type: "int", nullable: false),
                NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ShopAdmins", x => new { x.ShopId, x.NormalizedEmail });
                table.ForeignKey(
                    name: "FK_ShopAdmins_Shops_ShopId",
                    column: x => x.ShopId,
                    principalTable: "Shops",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ShopCustomers",
            columns: table => new
            {
                ShopId = table.Column<int>(type: "int", nullable: false),
                CustomerId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                JoinedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ShopCustomers", x => new { x.ShopId, x.CustomerId })
                    .Annotation("SqlServer:Clustered", false);
                table.ForeignKey(
                    name: "FK_ShopCustomers_AspNetUsers_CustomerId",
                    column: x => x.CustomerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_ShopCustomers_Shops_ShopId",
                    column: x => x.ShopId,
                    principalTable: "Shops",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        // Every account there is has a card at shop 1. The admin's account is not a customer:
        // the app takes it out again when it starts.
        migrationBuilder.Sql(
            """
            INSERT INTO [ShopCustomers] ([ShopId], [CustomerId], [JoinedAt])
            SELECT 1, [Id], SYSDATETIMEOFFSET() FROM [AspNetUsers];
            """);

        migrationBuilder.DropIndex(
            name: "IX_Visits_CustomerId_Day",
            table: "Visits");

        migrationBuilder.DropPrimaryKey(
            name: "PK_OpeningHours",
            table: "OpeningHours");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ClosedDays",
            table: "ClosedDays");

        migrationBuilder.DropIndex(
            name: "IX_Appointments_Day_StartsAt",
            table: "Appointments");

        // The one row of booking settings was number 1, so it is now the row of shop 1.
        migrationBuilder.RenameColumn(
            name: "Id",
            table: "BookingSettings",
            newName: "ShopId");

        foreach (var table in new[] { "VisitTokens", "Visits", "PointAdjustments", "OpeningHours", "ClosedDays", "Appointments" })
        {
            AddShopId(migrationBuilder, table);
        }

        migrationBuilder.AddPrimaryKey(
            name: "PK_OpeningHours",
            table: "OpeningHours",
            columns: new[] { "ShopId", "Day" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_ClosedDays",
            table: "ClosedDays",
            columns: new[] { "ShopId", "Day" });

        migrationBuilder.CreateIndex(
            name: "IX_VisitTokens_ShopId",
            table: "VisitTokens",
            column: "ShopId");

        migrationBuilder.CreateIndex(
            name: "IX_Visits_CustomerId",
            table: "Visits",
            column: "CustomerId");

        migrationBuilder.CreateIndex(
            name: "IX_Visits_ShopId_CustomerId_Day",
            table: "Visits",
            columns: new[] { "ShopId", "CustomerId", "Day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PointAdjustments_ShopId",
            table: "PointAdjustments",
            column: "ShopId");

        migrationBuilder.CreateIndex(
            name: "IX_Appointments_ShopId_Day_StartsAt",
            table: "Appointments",
            columns: new[] { "ShopId", "Day", "StartsAt" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ShopAdmins_NormalizedEmail",
            table: "ShopAdmins",
            column: "NormalizedEmail");

        migrationBuilder.CreateIndex(
            name: "IX_ShopCustomers_CustomerId",
            table: "ShopCustomers",
            column: "CustomerId");

        migrationBuilder.AddForeignKey(
            name: "FK_Appointments_Shops_ShopId",
            table: "Appointments",
            column: "ShopId",
            principalTable: "Shops",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_BookingSettings_Shops_ShopId",
            table: "BookingSettings",
            column: "ShopId",
            principalTable: "Shops",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ClosedDays_Shops_ShopId",
            table: "ClosedDays",
            column: "ShopId",
            principalTable: "Shops",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_OpeningHours_Shops_ShopId",
            table: "OpeningHours",
            column: "ShopId",
            principalTable: "Shops",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_PointAdjustments_Shops_ShopId",
            table: "PointAdjustments",
            column: "ShopId",
            principalTable: "Shops",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_Visits_Shops_ShopId",
            table: "Visits",
            column: "ShopId",
            principalTable: "Shops",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_VisitTokens_Shops_ShopId",
            table: "VisitTokens",
            column: "ShopId",
            principalTable: "Shops",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    // The shop a row belongs to. The rows that are there become shop 1's. The column gets no
    // default, so that every new row has to say which shop it is for.
    private static void AddShopId(MigrationBuilder migrationBuilder, string table)
    {
        migrationBuilder.AddColumn<int>(
            name: "ShopId",
            table: table,
            type: "int",
            nullable: true);

        migrationBuilder.Sql($"UPDATE [{table}] SET [ShopId] = 1;");

        migrationBuilder.AlterColumn<int>(
            name: "ShopId",
            table: table,
            type: "int",
            nullable: false,
            oldClrType: typeof(int),
            oldType: "int",
            oldNullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Appointments_Shops_ShopId",
            table: "Appointments");

        migrationBuilder.DropForeignKey(
            name: "FK_BookingSettings_Shops_ShopId",
            table: "BookingSettings");

        migrationBuilder.DropForeignKey(
            name: "FK_ClosedDays_Shops_ShopId",
            table: "ClosedDays");

        migrationBuilder.DropForeignKey(
            name: "FK_OpeningHours_Shops_ShopId",
            table: "OpeningHours");

        migrationBuilder.DropForeignKey(
            name: "FK_PointAdjustments_Shops_ShopId",
            table: "PointAdjustments");

        migrationBuilder.DropForeignKey(
            name: "FK_Visits_Shops_ShopId",
            table: "Visits");

        migrationBuilder.DropForeignKey(
            name: "FK_VisitTokens_Shops_ShopId",
            table: "VisitTokens");

        migrationBuilder.DropTable(
            name: "ShopAdmins");

        migrationBuilder.DropTable(
            name: "ShopCustomers");

        migrationBuilder.DropTable(
            name: "Shops");

        migrationBuilder.DropIndex(
            name: "IX_VisitTokens_ShopId",
            table: "VisitTokens");

        migrationBuilder.DropIndex(
            name: "IX_Visits_CustomerId",
            table: "Visits");

        migrationBuilder.DropIndex(
            name: "IX_Visits_ShopId_CustomerId_Day",
            table: "Visits");

        migrationBuilder.DropIndex(
            name: "IX_PointAdjustments_ShopId",
            table: "PointAdjustments");

        migrationBuilder.DropPrimaryKey(
            name: "PK_OpeningHours",
            table: "OpeningHours");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ClosedDays",
            table: "ClosedDays");

        migrationBuilder.DropIndex(
            name: "IX_Appointments_ShopId_Day_StartsAt",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "ShopId",
            table: "VisitTokens");

        migrationBuilder.DropColumn(
            name: "ShopId",
            table: "Visits");

        migrationBuilder.DropColumn(
            name: "ShopId",
            table: "PointAdjustments");

        migrationBuilder.DropColumn(
            name: "ShopId",
            table: "OpeningHours");

        migrationBuilder.DropColumn(
            name: "ShopId",
            table: "ClosedDays");

        migrationBuilder.DropColumn(
            name: "ShopId",
            table: "Appointments");

        migrationBuilder.RenameColumn(
            name: "ShopId",
            table: "BookingSettings",
            newName: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_OpeningHours",
            table: "OpeningHours",
            column: "Day");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ClosedDays",
            table: "ClosedDays",
            column: "Day");

        migrationBuilder.CreateIndex(
            name: "IX_Visits_CustomerId_Day",
            table: "Visits",
            columns: new[] { "CustomerId", "Day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Appointments_Day_StartsAt",
            table: "Appointments",
            columns: new[] { "Day", "StartsAt" },
            unique: true);
    }
}

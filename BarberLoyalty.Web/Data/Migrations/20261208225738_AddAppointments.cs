using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberLoyalty.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261208225738_AddAppointments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Appointments",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                CustomerId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                Day = table.Column<DateOnly>(type: "date", nullable: false),
                StartsAt = table.Column<TimeOnly>(type: "time", nullable: false),
                EndsAt = table.Column<TimeOnly>(type: "time", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Language = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Appointments", x => x.Id);
                table.ForeignKey(
                    name: "FK_Appointments_AspNetUsers_CustomerId",
                    column: x => x.CustomerId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "BookingSettings",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                AppointmentMinutes = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BookingSettings", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ClosedDays",
            columns: table => new
            {
                Day = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClosedDays", x => x.Day);
            });

        migrationBuilder.CreateTable(
            name: "OpeningHours",
            columns: table => new
            {
                Day = table.Column<int>(type: "int", nullable: false),
                Opens = table.Column<TimeOnly>(type: "time", nullable: false),
                Closes = table.Column<TimeOnly>(type: "time", nullable: false),
                BreakStarts = table.Column<TimeOnly>(type: "time", nullable: true),
                BreakEnds = table.Column<TimeOnly>(type: "time", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OpeningHours", x => x.Day);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Appointments_CustomerId",
            table: "Appointments",
            column: "CustomerId");

        migrationBuilder.CreateIndex(
            name: "IX_Appointments_Day_StartsAt",
            table: "Appointments",
            columns: new[] { "Day", "StartsAt" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Appointments");

        migrationBuilder.DropTable(
            name: "BookingSettings");

        migrationBuilder.DropTable(
            name: "ClosedDays");

        migrationBuilder.DropTable(
            name: "OpeningHours");
    }
}

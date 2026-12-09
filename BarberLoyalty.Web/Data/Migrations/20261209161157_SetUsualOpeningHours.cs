using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberLoyalty.Web.Data.Migrations;

// The shop is open every day, weekends included, from 10:00 to 21:00. A database that has no opening
// hours yet gets them, so that customers can book at once. One that has them keeps them: the barber
// may have changed them in the app. The length of an appointment is not set here: until the barber
// saves it, the usual 30 minutes apply.
/// <inheritdoc />
public partial class _20261209161157_SetUsualOpeningHours : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Day is the number of the day of the week: 0 is Sunday, 6 is Saturday.
        migrationBuilder.Sql(
            """
            IF NOT EXISTS (SELECT 1 FROM [OpeningHours])
            BEGIN
                INSERT INTO [OpeningHours] ([Day], [Opens], [Closes], [BreakStarts], [BreakEnds])
                VALUES
                    (0, '10:00', '21:00', NULL, NULL),
                    (1, '10:00', '21:00', NULL, NULL),
                    (2, '10:00', '21:00', NULL, NULL),
                    (3, '10:00', '21:00', NULL, NULL),
                    (4, '10:00', '21:00', NULL, NULL),
                    (5, '10:00', '21:00', NULL, NULL),
                    (6, '10:00', '21:00', NULL, NULL);
            END
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Nothing to undo: the barber may have changed the hours since, and the shop must not be
        // closed by going back. The hours can be changed in the app.
    }
}

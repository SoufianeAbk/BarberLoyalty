using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BarberLoyalty.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261209230301_AddShopSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // What a shop gives for a full card, as its barber writes it. Empty for the usual reward.
        migrationBuilder.AddColumn<string>(
            name: "Reward",
            table: "Shops",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: true);

        // Goes up with every visit and point change, so that two at the same moment are never
        // both worked out from the same card.
        migrationBuilder.AddColumn<int>(
            name: "CardVersion",
            table: "ShopCustomers",
            type: "int",
            nullable: false,
            defaultValue: 0);

        // From now on every visit and point change stores what it did to the card, so that a
        // shop that changes its program does not change what already happened. The columns start
        // empty, are filled in for the rows that are there, and are then required.
        migrationBuilder.AddColumn<bool>(name: "IsFreeVisit", table: "Visits", type: "bit", nullable: true);
        migrationBuilder.AddColumn<int>(name: "PointsAfter", table: "Visits", type: "int", nullable: true);
        migrationBuilder.AddColumn<int>(name: "PointsNeeded", table: "Visits", type: "int", nullable: true);
        migrationBuilder.AddColumn<int>(name: "PointsAfter", table: "PointAdjustments", type: "int", nullable: true);
        migrationBuilder.AddColumn<int>(name: "PointsNeeded", table: "PointAdjustments", type: "int", nullable: true);

        FillInWhatHappened(migrationBuilder);

        migrationBuilder.AlterColumn<bool>(
            name: "IsFreeVisit",
            table: "Visits",
            type: "bit",
            nullable: false,
            oldClrType: typeof(bool),
            oldType: "bit",
            oldNullable: true);

        foreach (var table in new[] { "Visits", "PointAdjustments" })
        {
            foreach (var column in new[] { "PointsAfter", "PointsNeeded" })
            {
                migrationBuilder.AlterColumn<int>(
                    name: column,
                    table: table,
                    type: "int",
                    nullable: false,
                    oldClrType: typeof(int),
                    oldType: "int",
                    oldNullable: true);
            }
        }
    }

    // Works out every card again from its visits and changes, with the number of points its shop
    // needs now: the rules that were in the app until here. It goes through all cards at once,
    // one entry of each at a time, in the order they happened.
    private static void FillInWhatHappened(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            SELECT e.[ShopId], e.[CustomerId], e.[IsVisit], e.[Id], e.[Kind], e.[Value], s.[PointsNeeded],
                ROW_NUMBER() OVER (
                    PARTITION BY e.[ShopId], e.[CustomerId]
                    ORDER BY e.[At], e.[IsVisit] DESC, e.[Id]) AS [Step],
                CAST(NULL AS int) AS [PointsBefore],
                CAST(NULL AS int) AS [PointsAfter]
            INTO #Entries
            FROM (
                SELECT [ShopId], [CustomerId], [VisitedAt] AS [At], 1 AS [IsVisit], [Id], 0 AS [Kind], 0 AS [Value]
                FROM [Visits]
                UNION ALL
                SELECT [ShopId], [CustomerId], [CreatedAt], 0, [Id], [Kind], [Value]
                FROM [PointAdjustments]
            ) AS e
            JOIN [Shops] AS s ON s.[Id] = e.[ShopId];

            CREATE CLUSTERED INDEX [IX_Entries] ON #Entries ([Step], [ShopId], [CustomerId]);

            DECLARE @step int = 1;
            WHILE EXISTS (SELECT 1 FROM #Entries WHERE [Step] = @step)
            BEGIN
                UPDATE e
                SET [PointsBefore] = ISNULL(p.[PointsAfter], 0)
                FROM #Entries AS e
                LEFT JOIN #Entries AS p
                    ON p.[Step] = @step - 1 AND p.[ShopId] = e.[ShopId] AND p.[CustomerId] = e.[CustomerId]
                WHERE e.[Step] = @step;

                -- A visit adds a point, or starts the card again when it was full. A paper card
                -- (kind 2) sets the points, and a correction adds or removes them.
                UPDATE #Entries
                SET [PointsAfter] = CASE
                    WHEN [IsVisit] = 1 THEN IIF([PointsBefore] >= [PointsNeeded], 0, [PointsBefore] + 1)
                    WHEN [Kind] = 2 THEN [Value]
                    WHEN [PointsBefore] + [Value] < 0 THEN 0
                    WHEN [PointsBefore] + [Value] > [PointsNeeded] THEN [PointsNeeded]
                    ELSE [PointsBefore] + [Value]
                END
                WHERE [Step] = @step;

                SET @step += 1;
            END;

            UPDATE v
            SET [IsFreeVisit] = IIF(e.[PointsBefore] >= e.[PointsNeeded], 1, 0),
                [PointsAfter] = e.[PointsAfter],
                [PointsNeeded] = e.[PointsNeeded]
            FROM [Visits] AS v
            JOIN #Entries AS e ON e.[IsVisit] = 1 AND e.[Id] = v.[Id];

            UPDATE a
            SET [PointsAfter] = e.[PointsAfter],
                [PointsNeeded] = e.[PointsNeeded]
            FROM [PointAdjustments] AS a
            JOIN #Entries AS e ON e.[IsVisit] = 0 AND e.[Id] = a.[Id];

            DROP TABLE #Entries;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IsFreeVisit",
            table: "Visits");

        migrationBuilder.DropColumn(
            name: "PointsAfter",
            table: "Visits");

        migrationBuilder.DropColumn(
            name: "PointsNeeded",
            table: "Visits");

        migrationBuilder.DropColumn(
            name: "Reward",
            table: "Shops");

        migrationBuilder.DropColumn(
            name: "CardVersion",
            table: "ShopCustomers");

        migrationBuilder.DropColumn(
            name: "PointsAfter",
            table: "PointAdjustments");

        migrationBuilder.DropColumn(
            name: "PointsNeeded",
            table: "PointAdjustments");
    }
}

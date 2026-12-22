// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises row-dependent window distances in persisted views.</summary>
public sealed class WindowDistancePersistenceTests
{
    /// <summary>View query ordered independently of its window partition.</summary>
    private const string ReadView = "SELECT id, rolling FROM telemetry_window ORDER BY id";

    /// <summary>Additional reading written after recovery.</summary>
    private const string AdditionalReading = "INSERT INTO telemetry VALUES (7, 'a', 50, 3)";

    /// <summary>Checks a view before and after checkpoint recovery and a subsequent write.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RowDependentFrameSurvivesCheckpointAndReopen()
    {
        using var root = new TransferRoot();
        var path = root.Combine("window-distance.dbrx");
        var token = CancellationToken.None;
        decimal[] initialSums = [10, 30, 60, 70, 100, 200];
        decimal[] extendedSums = [10, 30, 60, 70, 100, 200, 140];

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE telemetry (id INT PRIMARY KEY, sensor TEXT, reading INT, lookback INT)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO telemetry VALUES (1, 'a', 10, 0), (2, 'a', 20, 1), (3, 'a', 30, 2), (4, 'a', 40, 1), (5, 'b', 100, 2), (6, 'b', 200, 0)", token);
            _ = await database.ExecuteSqlAsync(
                "CREATE VIEW telemetry_window AS SELECT id, SUM(reading) OVER (PARTITION BY sensor ORDER BY id "
                + "ROWS BETWEEN lookback PRECEDING AND CURRENT ROW) AS rolling FROM telemetry",
                token);
            await AssertSumsAsync(database, initialSums);
            await database.CheckpointAsync(token);
        }

        await using (var reopened = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await AssertSumsAsync(reopened, initialSums);
            _ = await reopened.ExecuteSqlAsync(AdditionalReading, token);
            await AssertSumsAsync(reopened, extendedSums);
            await reopened.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await AssertSumsAsync(restored, extendedSums);
    }

    /// <summary>Verifies each ordered reading and its expected rolling sum.</summary>
    /// <param name="database">The open database.</param>
    /// <param name="expected">Expected sums in identifier order.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertSumsAsync(DatabaseFile database, decimal[] expected)
    {
        var rows = await database.Current.QuerySql(ReadView, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(index + 1);
            await Assert.That(rows[index]["rolling"]).IsEqualTo(expected[index]);
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks real SQLite integrity diagnostics and error limits.</summary>
public sealed class LiveRealIntegrityViolationTests
{
    /// <summary>Maximum large enough to return every inserted violation.</summary>
    private const int FullLimit = 10;

    /// <summary>Number of rows inserted in violation of the constraint.</summary>
    private const int ViolationCount = 3;

    /// <summary>SQLite's diagnostic for this fixture's check constraint.</summary>
    private const string Violation = "CHECK constraint failed in checked_values";

    /// <summary>Both integrity checks report violations and honor the requested error limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CheckViolationsRespectLimit()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = """
            CREATE TABLE checked_values (value INTEGER CHECK (value > 0));
            PRAGMA ignore_check_constraints = ON;
            INSERT INTO checked_values VALUES (-1), (-2), (-3);
            PRAGMA ignore_check_constraints = OFF;
            """);
        await using var verify = anchor.CreateCommand();
        verify.CommandText = "PRAGMA ignore_check_constraints";
        await Assert.That(await verify.ExecuteScalarAsync(CancellationToken.None)).IsEqualTo(0L);

        var database = LiveRealFixture.Database(anchor);
        var integrity = await SqliteLive.IntegrityCheckAsync(database, "main", FullLimit, CancellationToken.None).ToArrayAsync();
        var integrityLimited = await SqliteLive.IntegrityCheckAsync(database, "main", 1, CancellationToken.None).ToArrayAsync();
        var quick = await SqliteLive.QuickCheckAsync(database, "main", FullLimit, CancellationToken.None).ToArrayAsync();
        var quickLimited = await SqliteLive.QuickCheckAsync(database, "main", 1, CancellationToken.None).ToArrayAsync();
        await CheckAsync(integrity, ViolationCount);
        await CheckAsync(integrityLimited, 1);
        await CheckAsync(quick, ViolationCount);
        await CheckAsync(quickLimited, 1);
    }

    /// <summary>Checks the number and content of diagnostic rows.</summary>
    /// <param name="rows">Returned diagnostic rows.</param>
    /// <param name="expectedCount">Expected number of errors.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(IReadOnlyDictionary<string, object?>[] rows, int expectedCount)
    {
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        foreach (var row in rows)
        {
            await Assert.That(row["message"]).IsEqualTo(Violation);
        }
    }
}

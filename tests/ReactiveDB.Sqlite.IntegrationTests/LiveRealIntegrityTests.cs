// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integrity diagnostics against an actual in-memory SQLite database.</summary>
public sealed class LiveRealIntegrityTests
{
    /// <summary>Main SQLite schema.</summary>
    private const string Schema = "main";

    /// <summary>Diagnostic result column.</summary>
    private const string Message = "message";

    /// <summary>Maximum number of reported errors.</summary>
    private const int MaximumErrors = 10;

    /// <summary>Full and quick checks report a clean database containing generated data and an index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HealthyGeneratedColumnAndIndex_ReportOk()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE records (id INTEGER PRIMARY KEY, base INTEGER NOT NULL, doubled INTEGER AS (base * 2) STORED); "
            + "CREATE INDEX records_doubled ON records(doubled); INSERT INTO records(id,base) VALUES (1,4),(2,7)");
        var database = LiveRealFixture.Database(anchor);
        var full = await SqliteLive.IntegrityCheckAsync(database, Schema, MaximumErrors, CancellationToken.None).ToArrayAsync();
        var quick = await SqliteLive.QuickCheckAsync(database, Schema, MaximumErrors, CancellationToken.None).ToArrayAsync();
        await Assert.That(full.Length).IsEqualTo(1);
        await Assert.That(quick.Length).IsEqualTo(1);
        await Assert.That(full[0][Message]).IsEqualTo("ok");
        await Assert.That(quick[0][Message]).IsEqualTo("ok");
        var values = await database.QueryAsync(
            static command => command.CommandText = "SELECT doubled FROM records ORDER BY id",
            null,
            static row => row.GetInt64(0),
            CancellationToken.None).ToArrayAsync();
        const int expectedCount = 2;
        const long first = 8;
        const long second = 14;
        await Assert.That(values.Length).IsEqualTo(expectedCount);
        await Assert.That(values[0]).IsEqualTo(first);
        await Assert.That(values[1]).IsEqualTo(second);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks interval component preservation through file recovery.</summary>
public sealed class IntervalStorageTests
{
    /// <summary>Replays scalar and nested list interval changes then consolidates the checkpoint.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task JournalAndCheckpoint()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "intervals.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE spans (id INTEGER PRIMARY KEY, scalar INTERVAL, nested INTERVAL[][])", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO spans VALUES (1, CAST('1 month' AS INTERVAL), [[CAST('1 day' AS INTERVAL),NULL],[]])", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("UPDATE spans SET scalar = CAST('-2 months 3 days 4 microseconds' AS INTERVAL) WHERE id = 1", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO spans VALUES (2,NULL,NULL)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync(
                    "CREATE TABLE empty_spans AS SELECT NULL::INTERVAL[] AS periods WHERE FALSE",
                    CancellationToken.None);
                _ = await database.ExecuteSqlAsync(
                    "CREATE TABLE extremes AS SELECT INTERVAL '-2147483648 months 2147483647 days -9223372036854775808 microseconds' AS span",
                    CancellationToken.None);
            }

            await using (var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await CheckAsync(recovered);
                await recovered.CheckpointAsync(CancellationToken.None);
            }

            await using var consolidated = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await CheckAsync(consolidated);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Checks values including independent month and day components.</summary>
    /// <param name="database">Recovered file.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(DatabaseFile database)
    {
        const int months = -2;
        const int days = 3;
        const long microseconds = 4;
        const string sql = "SELECT scalar, nested[1][1] AS day, nested[1][2] AS missing, array_length(nested[2]) AS empty_size FROM spans ORDER BY id";
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var scalar = (Interval)rows[0]["scalar"]!;
        await Assert.That(scalar.Months).IsEqualTo(months);
        await Assert.That(scalar.Days).IsEqualTo(days);
        await Assert.That(scalar.Microseconds).IsEqualTo(microseconds);
        await Assert.That(rows[0]["day"]).IsEqualTo(new Interval(0, 1, 0));
        await Assert.That(rows[0]["missing"]).IsNull();
        await Assert.That(rows[0]["empty_size"]).IsEqualTo(0);
        await Assert.That(rows[1]["scalar"]).IsNull();
        await Assert.That(rows[1]["day"]).IsNull();
        var column = await database.Current.QuerySql("DESCRIBE empty_spans", CancellationToken.None).SingleAsync();
        await Assert.That(column["column_type"]).IsEqualTo("INTERVAL[]");
        var saved = await database.Current.QuerySql("SELECT span FROM extremes", CancellationToken.None).SingleAsync();
        var extreme = (Interval)saved["span"]!;
        await Assert.That(extreme.Months).IsEqualTo(int.MinValue);
        await Assert.That(extreme.Days).IsEqualTo(int.MaxValue);
        await Assert.That(extreme.Microseconds).IsEqualTo(long.MinValue);
    }
}

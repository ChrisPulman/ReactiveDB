// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Preserves offset seconds and microseconds through durable SQL storage.</summary>
public sealed class TimeWithOffsetStorageTests
{
    /// <summary>Checks every supported offset at a fractional local time.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task OffsetRange()
    {
        const int limit = 57_599;
        const long local = 43_200_123_456;
        var count = 0;
        for (var offset = -limit; offset <= limit; offset++)
        {
            var value = new TimeWithOffset(local, offset);
            if (TimeWithOffset.Parse(value.ToString()) == value)
            {
                count++;
            }
        }

        await Assert.That(count).IsEqualTo(limit + limit + 1);
        await Assert.That(TimeWithOffset.TryParse("24:00:00.000001+00", out _)).IsFalse();
    }

    /// <summary>Retains microseconds and offset seconds when extracting JSON text.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task JsonRoundTrip()
    {
        const string sql = "SELECT json_extract_string(to_json(CAST('12:34:56.123456+01:02:03' AS TIMETZ)), '$')::TIMETZ::VARCHAR AS text";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["text"]).IsEqualTo("12:34:56.123456+01:02:03");
    }

    /// <summary>Replays the journal and restores a compacted checkpoint.</summary>
    /// <param name="declaration">Offset time spelling.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("TIMETZ")]
    [Arguments("TIME WITH TIME ZONE")]
    public async Task JournalAndCheckpoint(string declaration)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "time.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync($"CREATE TABLE clocks (id INTEGER PRIMARY KEY, value {declaration})", CancellationToken.None);
                const string insert = "INSERT INTO clocks VALUES (1, '12:34:56.123456+01:02:03'), (2, '24:00:00-15:59:59'), "
                    + "(3, '00:00:00.000001+15:59:59'), (4, '03:00:00+03'), (5, '01:00:00+01'), (6, NULL)";
                _ = await database.ExecuteSqlAsync(insert, CancellationToken.None);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await CheckAsync(database);
                await database.CheckpointAsync(CancellationToken.None);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await CheckAsync(restored);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Checks the recovered typed value through its invariant representation.</summary>
    /// <param name="database">Recovered database.</param>
    /// <returns>The assertion task.</returns>
    private static async Task CheckAsync(DatabaseFile database)
    {
        var row = await database.Current.QuerySql("SELECT value::VARCHAR AS text FROM clocks WHERE id = 1", CancellationToken.None).SingleAsync();
        await Assert.That(row["text"]).IsEqualTo("12:34:56.123456+01:02:03");
        const string query = "SELECT id, value, timetz_byte_comparable(value) AS k FROM clocks WHERE value IS NOT NULL ORDER BY value";
        var rows = await database.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(",", Array.ConvertAll(rows, static r => r["id"]!.ToString()))).IsEqualTo("3,4,5,1,2");
        await Assert.That(rows[^1]["value"]!.ToString()).IsEqualTo("24:00:00.000000-15:59:59");
        for (var index = 1; index < rows.Length; index++)
        {
            await Assert.That((ulong)rows[index]["k"]!).IsGreaterThan((ulong)rows[index - 1]["k"]!);
        }
    }
}

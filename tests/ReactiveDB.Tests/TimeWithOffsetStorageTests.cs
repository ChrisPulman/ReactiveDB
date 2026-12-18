// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Preserves offset seconds and microseconds through durable SQL storage.</summary>
public sealed class TimeWithOffsetStorageTests
{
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
                _ = await database.ExecuteSqlAsync("INSERT INTO clocks VALUES (1, '12:34:56.123456+01:02:03')", CancellationToken.None);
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
        var row = await database.Current.QuerySql("SELECT value::VARCHAR AS text FROM clocks", CancellationToken.None).SingleAsync();
        await Assert.That(row["text"]).IsEqualTo("12:34:56.123456+01:02:03");
    }
}

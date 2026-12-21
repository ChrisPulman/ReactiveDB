// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies migration of named SQLite records and query projections.</summary>
public sealed class SqliteNamedMigrationTests
{
    /// <summary>Input table name.</summary>
    private const string TableName = "events";

    /// <summary>Sensor field name.</summary>
    private const string SensorName = "sensor";

    /// <summary>Number of fixture records and columns.</summary>
    private const int RecordCount = 3;

    /// <summary>Number of distinct sensors.</summary>
    private const int SensorCount = 2;

    /// <summary>Query yielding unique sensor identifiers.</summary>
    private const string SensorQuery = "SELECT DISTINCT sensor FROM sqlite_scan('input','events') ORDER BY sensor";

    /// <summary>Destination keyed by each imported integer.</summary>
    private static readonly TableDefinition<long, long> Keys = new("keys", static row => row);

    /// <summary>Named columns and query projections feed typed converters.</summary>
    /// <param name="query">Whether to import query results.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ImportsNamedValues(bool query)
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        var result = query
            ? await SqliteMigration.ImportQueryAsync(
                database,
                source,
                SensorQuery,
                Keys,
                static row => (long)row[SensorName]!,
                new() { ExpectedRows = SensorCount, ExpectedColumns = 1 },
                CancellationToken.None)
            : await SqliteMigration.ImportNamedAsync(
                database,
                source,
                TableName,
                Keys,
                static row => ((long)row[SensorName]! * RecordCount) + (long)row["tick"]!,
                new() { ExpectedRows = RecordCount, ExpectedColumns = RecordCount },
                CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo((long)(query ? SensorCount : RecordCount));
        await Assert.That(database.Current.Open(Keys).Current.Rows.Count).IsEqualTo(query ? SensorCount : RecordCount);
    }

    /// <summary>Width validation rejects publication for both import routes.</summary>
    /// <param name="query">Whether to import query results.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WidthFailureRollsBack(bool query)
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        await Assert.ThrowsAsync<FormatException>(async () =>
        {
            if (query)
            {
                _ = await SqliteMigration.ImportQueryAsync(database, source, SensorQuery, Keys, static row => (long)row[SensorName]!, new() { ExpectedColumns = RecordCount }, CancellationToken.None);
            }
            else
            {
                _ = await SqliteMigration.ImportNamedAsync(database, source, TableName, Keys, static row => (long)row[SensorName]!, new() { ExpectedColumns = 1 }, CancellationToken.None);
            }
        });
        await Assert.That(database.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Both durable overloads persist typed results across reopen.</summary>
    /// <param name="query">Whether to import query results.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DurableRoundTrip(bool query)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "named.dbrx");
            var schema = new DatabaseSchema().Register(Keys, SqliteMigrationJson.Default.Int64Array);
            await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
            await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                var result = query
                    ? await SqliteMigration.ImportQueryAsync(
                        database,
                        source,
                        SensorQuery,
                        Keys,
                        static row => (long)row[SensorName]!,
                        new() { BatchRows = 1 },
                        CancellationToken.None)
                    : await SqliteMigration.ImportNamedAsync(
                        database,
                        source,
                        TableName,
                        Keys,
                        static row => ((long)row[SensorName]! * RecordCount) + (long)row["tick"]!,
                        new() { BatchRows = 1 },
                        CancellationToken.None);
                await Assert.That(result.Rows).IsEqualTo((long)(query ? SensorCount : RecordCount));
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Open(Keys).Current.Rows.Count).IsEqualTo(query ? SensorCount : RecordCount);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks real projected reads treat injection-shaped identifiers as literal names.</summary>
public sealed class LiveRealIdentifierTests
{
    /// <summary>Sentinel relation name.</summary>
    private const string Sentinel = "sentinel";

    /// <summary>SQLite main schema.</summary>
    private const string Schema = "main";

    /// <summary>Literal table name containing a quote and SQL punctuation.</summary>
    private const string Table = "data\"; DROP TABLE sentinel;--";

    /// <summary>Literal column name containing executable-looking SQL.</summary>
    private const string Column = "value\"); DROP TABLE sentinel;--";

    /// <summary>Expected hostile-name column value.</summary>
    private const long Expected = 42;

    /// <summary>Projection quoting selects real hostile identifiers without executing their contents.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectedReadsQuoteTableAndColumnsIndependently()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = """
            CREATE TABLE sentinel(id INTEGER);
            INSERT INTO sentinel VALUES(1);
            CREATE TABLE "data""; DROP TABLE sentinel;--"("value""); DROP TABLE sentinel;--" INTEGER, "ordinary" TEXT);
            INSERT INTO "data""; DROP TABLE sentinel;--" VALUES(42,'safe');
            """);
        var database = LiveRealFixture.Database(anchor);
        string[] columns = [Column, "ordinary"];
        var rows = await SqliteLive.ReadTableAsync(
            database,
            Table,
            Schema,
            columns,
            static record => (Value: record.GetInt64(0), Text: record.GetString(1)),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Value).IsEqualTo(Expected);
        await Assert.That(rows[0].Text).IsEqualTo("safe");
        var sentinel = await SqliteLive.ReadTableAsync(database, Sentinel, Schema, static record => record.GetInt64(0), CancellationToken.None).SingleAsync();
        await Assert.That(sentinel).IsEqualTo(1L);
    }

    /// <summary>An injection-shaped missing column raises a provider error instead of executing extra SQL.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingHostileProjectionCannotExecuteStatements()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE sentinel(id INTEGER); INSERT INTO sentinel VALUES(1)");
        var database = LiveRealFixture.Database(anchor);
        string[] columns = [Column];
        await Assert.That(async () => await SqliteLive.ReadTableAsync(
            database,
            Sentinel,
            Schema,
            columns,
            static record => record.GetValue(0),
            CancellationToken.None).ToArrayAsync()).Throws<Microsoft.Data.Sqlite.SqliteException>();
        var rows = await SqliteLive.ReadTableAsync(database, Sentinel, Schema, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks live SQLite scan filters bind SQL-shaped text as data.</summary>
public sealed class LiveRealScanParameterTests
{
    /// <summary>Value containing SQL punctuation and non-ASCII characters.</summary>
    private const string Payload = "' OR 1=1; DROP TABLE items; -- 東京😀";

    /// <summary>Name of the value parameter.</summary>
    private const string ValueParameter = "@value";

    /// <summary>Stored row identifier for the SQL-shaped value.</summary>
    private const long PayloadId = 2;

    /// <summary>Number of rows in the fixture.</summary>
    private const int RowCount = 3;

    /// <summary>Fixture table name.</summary>
    private const string Table = "items";

    /// <summary>SQLite schema name.</summary>
    private const string Schema = "main";

    /// <summary>Filtered text column.</summary>
    private const string Content = "content";

    /// <summary>Exact filtering treats quotes, semicolons and Unicode as one bound value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlShapedUnicodeTextMatchesOnlyItsRow()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE items(id INTEGER PRIMARY KEY, content TEXT NOT NULL); "
            + "INSERT INTO items VALUES(1, 'ordinary'), (3, 'another')");
        var database = LiveRealFixture.Database(anchor);
        var parameters = new Dictionary<string, object?> { [ValueParameter] = Payload };
        var written = await database.ExecuteAsync(
            static command => command.CommandText = "INSERT INTO items(id, content) VALUES(2, @value)",
            parameters,
            CancellationToken.None);
        await Assert.That(written).IsEqualTo(1);

        var scan = new RelationalScan { Columns = ["id", Content], Filters = [new(Content, RelationalComparison.Equal, Payload)] };
        var rows = await SqliteLive.ScanAsync(database, Table, Schema, scan, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(PayloadId);
        await Assert.That(rows[0][Content]).IsEqualTo(Payload);

        var projected = await SqliteLive.ScanAsync(
            database,
            Table,
            Schema,
            scan,
            static record => (Id: record.GetInt64(0), Content: record.GetString(1)),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(projected.Length).IsEqualTo(1);
        await Assert.That(projected[0]).IsEqualTo((PayloadId, Payload));

        var all = await SqliteLive.ScanAsync(database, Table, Schema, new(), CancellationToken.None).ToArrayAsync();
        await Assert.That(all.Length).IsEqualTo(RowCount);
    }
}

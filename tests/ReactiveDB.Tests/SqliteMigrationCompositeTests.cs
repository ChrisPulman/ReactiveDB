// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bulk migration of composite-key SQLite tables and binary values.</summary>
public sealed class SqliteMigrationCompositeTests
{
    /// <summary>Source and destination table name.</summary>
    private const string TableName = "events";

    /// <summary>Payload column name.</summary>
    private const string ValueColumn = "value";

    /// <summary>First key column name.</summary>
    private const string SensorColumn = "sensor";

    /// <summary>Second key column name.</summary>
    private const string TickColumn = "tick";

    /// <summary>SQLite serial type for two-byte text.</summary>
    private const byte TextSerial = 17;

    /// <summary>SQLite serial type for a two-byte blob.</summary>
    private const byte BlobSerial = 16;

    /// <summary>Rows in the small index fixture.</summary>
    private const int RowCount = 3;

    /// <summary>Second key value.</summary>
    private const long SecondKey = 2;

    /// <summary>Imports declaration-order columns from records stored in composite primary-key order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeKeyAndProjection()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        var database = new Database();
        var result = await SqliteMigration.ImportTablesAsync(database, source, [TableName], 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo((long)RowCount);
        await Assert.That(result.Atomic).IsTrue();
        var rows = await database.Current.QuerySql("SELECT * FROM events ORDER BY sensor, tick DESC", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(string.Join(",", rows[0].Keys)).IsEqualTo("value,sensor,tick");
        await Assert.That(rows[0][ValueColumn]).IsEqualTo("v2");
        await Assert.That(rows[0][SensorColumn]).IsEqualTo(1L);
        await Assert.That(rows[0][TickColumn]).IsEqualTo(SecondKey);
        await Assert.That(rows[1][ValueColumn]).IsEqualTo("v1");
        await Assert.That(rows[1][SensorColumn]).IsEqualTo(1L);
        await Assert.That(rows[1][TickColumn]).IsEqualTo(1L);
        await Assert.That(rows[2][ValueColumn]).IsEqualTo("v1");
        await Assert.That(rows[2][SensorColumn]).IsEqualTo(SecondKey);
        await Assert.That(rows[2][TickColumn]).IsEqualTo(1L);

        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO events VALUES ('duplicate',1,2)", CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        _ = await database.ExecuteSqlAsync("INSERT INTO events VALUES ('distinct',2,2)", CancellationToken.None);
    }

    /// <summary>Disposing ordinal import after its first row leaves the caller-owned snapshot readable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialImportRead()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var entry = await source.ReadSchemaAsync(CancellationToken.None).FirstAsync(static item => item.Name == TableName);
        var info = SqliteLogicalRow.Describe(entry);
        using var operation = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var sequence = source.ReadImportRowsAsync(entry.RootPage, info, SqliteGeneratedPlan.Bind(info), operation.Token);
        var row = await sequence.FirstAsync(reader.Token);
        await Assert.That(row[0]).IsEqualTo("v2");
        var complete = await source.ReadNamedRowsAsync(TableName, CancellationToken.None).ToArrayAsync();
        await Assert.That(complete.Length).IsEqualTo(RowCount);
    }

    /// <summary>Profiles and transfers binary storage classes without text conversion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryValues()
    {
        // The fixture's three two-byte text fields become two-byte blobs by changing their SQLite serial types.
        var bytes = SqliteIndexFixtures.Small();
        int[] serialOffsets = [1005, 1013, 1021];
        foreach (var offset in serialOffsets)
        {
            await Assert.That(bytes[offset]).IsEqualTo(TextSerial);
            bytes[offset] = BlobSerial;
        }

        await using var stream = new MemoryStream(bytes);
        await using var source = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        var original = await source.ReadNamedRowsAsync(TableName, CancellationToken.None).ToArrayAsync();
        await Assert.That(Convert.ToHexString((byte[])original[0][ValueColumn]!)).IsEqualTo("7632");
        var database = new Database();
        var result = await SqliteMigration.ImportTablesAsync(database, source, [TableName], 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo((long)RowCount);
        var schema = await database.Current.QuerySql("SELECT type FROM pragma_table_info('events') WHERE name = 'value'", CancellationToken.None).SingleAsync();
        await Assert.That(schema["type"]).IsEqualTo("BLOB");
        var rows = await database.Current.QuerySql("SELECT value FROM events ORDER BY sensor, tick DESC", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(Convert.ToHexString(((Blob)rows[0][ValueColumn]!).Bytes)).IsEqualTo("7632");
        await Assert.That(Convert.ToHexString(((Blob)rows[1][ValueColumn]!).Bytes)).IsEqualTo("7631");
        await Assert.That(Convert.ToHexString(((Blob)rows[2][ValueColumn]!).Bytes)).IsEqualTo("7631");
    }
}

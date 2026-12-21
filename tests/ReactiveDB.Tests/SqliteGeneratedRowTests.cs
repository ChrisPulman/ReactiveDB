// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks generated column metadata and row projection from a SQLite snapshot.</summary>
public sealed class SqliteGeneratedRowTests
{
    /// <summary>Fixture table name.</summary>
    private const string TableName = "readings";

    /// <summary>Virtual double column name.</summary>
    private const string DoubleColumn = "doubled";

    /// <summary>Stored generated text column name.</summary>
    private const string StampColumn = "stamp";

    /// <summary>Virtual total column name.</summary>
    private const string TotalColumn = "total";

    /// <summary>Number of fixture rows.</summary>
    private const int RowCount = 2;

    /// <summary>Number of declared columns.</summary>
    private const int ColumnCount = 6;

    /// <summary>Number of stored fields in each physical row.</summary>
    private const int StoredFieldCount = 4;

    /// <summary>Second row identifier.</summary>
    private const long SecondId = 2;

    /// <summary>First raw value.</summary>
    private const long RawValue = 10;

    /// <summary>First computed double.</summary>
    private const long DoubleValue = 20;

    /// <summary>First computed total.</summary>
    private const long TotalValue = 21;

    /// <summary>Reports declaration order, generated expressions and physical positions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribeGeneratedColumns()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        var table = await snapshot.DescribeTableAsync(TableName, CancellationToken.None);
        await Assert.That(table.Columns.Count).IsEqualTo(ColumnCount);
        string[] names = ["id", "raw", DoubleColumn, "tag", StampColumn, TotalColumn];
        int[] storage = [0, 1, -1, 2, 3, -1];
        string?[] expressions = [null, null, "raw * 2", null, "upper ( tag ) || ':' || id", "doubled + id"];
        bool[] virtualColumns = [false, false, true, false, false, true];
        bool[] storedColumns = [false, false, false, false, true, false];
        for (var index = 0; index < names.Length; index++)
        {
            var column = table.Columns[index];
            await Assert.That(column.Name).IsEqualTo(names[index]);
            await Assert.That(column.Ordinal).IsEqualTo(index);
            await Assert.That(column.StorageOrdinal).IsEqualTo(storage[index]);
            await Assert.That(column.GeneratedSql).IsEqualTo(expressions[index]);
            await Assert.That(column.IsVirtual).IsEqualTo(virtualColumns[index]);
            await Assert.That(column.IsStored).IsEqualTo(storedColumns[index]);
        }
    }

    /// <summary>Physical records omit virtual values while named and SQL reads materialize them in declaration order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsPhysicalAndGeneratedRows()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, false, CancellationToken.None);
        var physical = await snapshot.ReadTableAsync(TableName, CancellationToken.None).ToArrayAsync();
        await Assert.That(physical.Length).IsEqualTo(RowCount);
        await Assert.That(physical[0].RowId).IsEqualTo(1L);
        await Assert.That(physical[0].Values.Count).IsEqualTo(StoredFieldCount);
        await Assert.That(physical[0].Values[0]).IsNull();
        await Assert.That(physical[0].Values[1]).IsEqualTo(RawValue);
        await Assert.That(physical[0].Values[2]).IsEqualTo("ab");
        await Assert.That(physical[0].Values[3]).IsEqualTo("AB:1");
        await Assert.That(physical[1].RowId).IsEqualTo(SecondId);
        await Assert.That(physical[1].Values.Count).IsEqualTo(StoredFieldCount);
        await Assert.That(physical[1].Values[1]).IsNull();
        await Assert.That(physical[1].Values[2]).IsEqualTo("xy");
        await Assert.That(physical[1].Values[3]).IsEqualTo("XY:2");

        var named = await snapshot.ReadNamedRowsAsync(TableName, CancellationToken.None).ToArrayAsync();
        await CheckRows(named);
        var queried = await snapshot.QuerySqliteAsync(
            "SELECT id,raw,doubled,tag,stamp,total FROM sqlite_scan('input','readings') ORDER BY id",
            CancellationToken.None).ToArrayAsync();
        await CheckRows(queried);
        var filtered = await snapshot.QuerySqliteAsync(
            "SELECT id FROM sqlite_scan('input','readings') WHERE doubled > 15 ORDER BY id",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(filtered.Length).IsEqualTo(1);
        await Assert.That(filtered[0]["id"]).IsEqualTo((object)1L);
    }

    /// <summary>Checks generated values, dependencies and null propagation for both rows.</summary>
    /// <param name="rows">Named rows in identifier order.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRows(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(string.Join(",", rows[0].Keys)).IsEqualTo("id,raw,doubled,tag,stamp,total");
        await Assert.That(rows[0]["id"]).IsEqualTo((object)1L);
        await Assert.That(rows[0]["raw"]).IsEqualTo((object)RawValue);
        await Assert.That(rows[0][DoubleColumn]).IsEqualTo((object)DoubleValue);
        await Assert.That(rows[0]["tag"]).IsEqualTo((object)"ab");
        await Assert.That(rows[0][StampColumn]).IsEqualTo((object)"AB:1");
        await Assert.That(rows[0][TotalColumn]).IsEqualTo((object)TotalValue);
        await Assert.That(rows[1]["id"]).IsEqualTo((object)SecondId);
        await Assert.That(rows[1]["raw"]).IsNull();
        await Assert.That(rows[1][DoubleColumn]).IsNull();
        await Assert.That(rows[1]["tag"]).IsEqualTo((object)"xy");
        await Assert.That(rows[1][StampColumn]).IsEqualTo((object)"XY:2");
        await Assert.That(rows[1][TotalColumn]).IsNull();
    }
}

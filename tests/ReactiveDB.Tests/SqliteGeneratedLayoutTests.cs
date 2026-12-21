// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;

namespace ReactiveDB.Tests;

/// <summary>Checks generated-column metadata and physical SQLite record layout.</summary>
public sealed class SqliteGeneratedLayoutTests
{
    /// <summary>Third physical slot.</summary>
    private const int ThirdSlot = 2;

    /// <summary>Fourth physical slot.</summary>
    private const int FourthSlot = 3;

    /// <summary>Fifth physical slot.</summary>
    private const int FifthSlot = 4;

    /// <summary>Checks ordinary rowid records with virtual and stored columns between physical fields.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RowIdLayout()
    {
        const string sql = "CREATE TABLE sample (id INTEGER PRIMARY KEY, virtual_value INTEGER AS (id + 1), "
            + "value INTEGER, stored_value INTEGER GENERATED ALWAYS AS (value * 2) STORED, tail TEXT)";
        var table = SqliteTableInfo.Parse(sql);
        await Assert.That(table.WithoutRowId).IsFalse();
        await CheckLayout(table, [0, -1, 1, ThirdSlot, FourthSlot]);
        await Assert.That(table.Columns[0].IsRowIdAlias).IsTrue();
        await CheckGenerated(table.Columns[1], "id+1", stored: false);
        await CheckGenerated(table.Columns[3], "value*2", stored: true);
        await CheckOrdinary(table.Columns[0]);
        await CheckOrdinary(table.Columns[2]);
        await CheckOrdinary(table.Columns[4]);
    }

    /// <summary>Composite keys precede stored payloads while virtual fields consume no slots.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task WithoutRowIdLayout()
    {
        const string sql = "CREATE TABLE sample (value INTEGER, virtual_value INTEGER AS (value + 1) VIRTUAL, "
            + "second INTEGER, stored_value INTEGER AS (value * 2) STORED, first TEXT, tail TEXT, "
            + "PRIMARY KEY(first, second)) WITHOUT ROWID";
        var table = SqliteTableInfo.Parse(sql);
        await Assert.That(table.WithoutRowId).IsTrue();
        await CheckLayout(table, [ThirdSlot, -1, 1, FourthSlot, 0, FifthSlot]);
        await Assert.That(table.Columns[2].PrimaryKeyOrdinal).IsEqualTo(ThirdSlot);
        await Assert.That(table.Columns[4].PrimaryKeyOrdinal).IsEqualTo(1);
        await CheckGenerated(table.Columns[1], "value+1", stored: false);
        await CheckGenerated(table.Columns[3], "value*2", stored: true);
    }

    /// <summary>Rejects generated keys and definitions with no ordinary physical column.</summary>
    /// <param name="sql">Invalid table declaration.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("CREATE TABLE t (a INTEGER, b INTEGER AS (a + 1) PRIMARY KEY)")]
    [Arguments("CREATE TABLE t (a INTEGER, b INTEGER AS (a + 1) STORED, PRIMARY KEY(b)) WITHOUT ROWID")]
    [Arguments("CREATE TABLE t (a INTEGER AS (1))")]
    [Arguments("CREATE TABLE t (a INTEGER AS (1) STORED, b INTEGER AS (2) VIRTUAL)")]
    public async Task InvalidDeclarations(string sql) =>
        await Assert.That(() => SqliteTableInfo.Parse(sql)).Throws<InvalidDataException>();

    /// <summary>Checks declaration and storage ordinals together.</summary>
    /// <param name="table">Parsed table.</param>
    /// <param name="storage">Expected storage ordinals.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckLayout(SqliteTableInfo table, int[] storage)
    {
        await Assert.That(table.Columns.Count).IsEqualTo(storage.Length);
        for (var index = 0; index < storage.Length; index++)
        {
            await Assert.That(table.Columns[index].Ordinal).IsEqualTo(index);
            await Assert.That(table.Columns[index].StorageOrdinal).IsEqualTo(storage[index]);
        }
    }

    /// <summary>Checks the expression and storage mode of a generated column.</summary>
    /// <param name="column">Parsed column.</param>
    /// <param name="expression">Expected expression without whitespace or enclosing parentheses.</param>
    /// <param name="stored">Whether the column is stored.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckGenerated(SqliteColumnInfo column, string expression, bool stored)
    {
        await Assert.That(column.GeneratedSql).IsNotNull();
        await Assert.That(column.GeneratedSql!.Replace(" ", string.Empty, StringComparison.Ordinal).Trim('(', ')')).IsEqualTo(expression);
        await Assert.That(column.IsStored).IsEqualTo(stored);
        await Assert.That(column.IsVirtual).IsEqualTo(!stored);
    }

    /// <summary>Checks an ordinary column has no generation metadata.</summary>
    /// <param name="column">Parsed column.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckOrdinary(SqliteColumnInfo column)
    {
        await Assert.That(column.GeneratedSql).IsNull();
        await Assert.That(column.IsStored).IsFalse();
        await Assert.That(column.IsVirtual).IsFalse();
    }
}

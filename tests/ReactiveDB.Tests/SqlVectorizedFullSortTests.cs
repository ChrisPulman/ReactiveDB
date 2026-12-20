// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks full ordered scans against the row engine at vector batch boundaries.</summary>
public sealed class SqlVectorizedFullSortTests
{
    /// <summary>Expected unfiltered full-sort plan.</summary>
    private const string SortPlan = "scan, sort, projection";

    /// <summary>Expected filtered full-sort plan.</summary>
    private const string FilteredSortPlan = "scan, filter, sort, projection";

    /// <summary>Verifies unique integer, text and double keys in both directions across scan batches.</summary>
    /// <param name="rows">Number of generated rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2048)]
    [Arguments(2049)]
    public async Task UnboundedSortMatchesRowEngine(int rows)
    {
        var db = await CreateAsync(rows);
        foreach (var column in new[] { "id", "label", "value" })
        {
            foreach (var direction in new[] { "ASC", "DESC" })
            {
                var sql = $"SELECT id, label, value FROM t ORDER BY {column} {direction}";
                var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SortPlan);
                await Assert.That((sql, result.StartsWith('!'))).IsEqualTo((sql, false));
                await Assert.That((sql, result.AsSpan().Count('\n'))).IsEqualTo((sql, rows));

                var filtered = $"SELECT id, label, value FROM t WHERE id >= 0 ORDER BY {column} {direction}";
                result = await SqlVectorizedFixture.AssertEquivalentAsync(db, filtered, FilteredSortPlan);
                await Assert.That((filtered, result.StartsWith('!'))).IsEqualTo((filtered, false));
            }
        }
    }

    /// <summary>Checks an unbounded offset beyond the input and overflow of the bounded page size.</summary>
    /// <param name="column">Sort key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id")]
    [Arguments("label")]
    [Arguments("value")]
    public async Task OffsetAndOverflowUseFullSort(string column)
    {
        const int rowCount = SqlVectorizedScan.Capacity + 1;
        const int beyondEnd = rowCount + 1;
        var db = await CreateAsync(rowCount);
        var offsetSql = string.Create(CultureInfo.InvariantCulture, $"SELECT id, label, value FROM t ORDER BY {column} OFFSET {beyondEnd}");
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(db, offsetSql, SortPlan);
        await Assert.That(empty).IsEqualTo(string.Empty);

        var overflowSql = string.Create(CultureInfo.InvariantCulture, $"SELECT id, label, value FROM t WHERE id >= 0 ORDER BY {column} DESC LIMIT {int.MaxValue} OFFSET 1");
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, overflowSql, FilteredSortPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(rowCount - 1);
    }

    /// <summary>Creates rows with distinct values for each sortable type.</summary>
    /// <param name="rows">Number of rows to generate.</param>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync(int rows)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, label VARCHAR, value DOUBLE)", CancellationToken.None);
        var insert = string.Create(CultureInfo.InvariantCulture, $"INSERT INTO t SELECT i, CAST(i AS VARCHAR), i * 0.25 FROM range({rows}) r(i)");
        _ = await db.ExecuteSqlAsync(insert, CancellationToken.None);
        return db;
    }
}

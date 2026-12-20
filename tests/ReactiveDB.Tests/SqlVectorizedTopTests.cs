// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordered integer pages against the row engine, including stable ties and nullable sort keys.</summary>
public sealed class SqlVectorizedTopTests
{
    /// <summary>Verifies filtered and unfiltered ordered pages and the scalar fallbacks.</summary>
    /// <param name="clause">Filter and order specification.</param>
    /// <param name="operators">Expected physical operators.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ORDER BY a LIMIT 2", "scan, top n, projection")]
    [Arguments("WHERE s = 'x' AND a > 0 ORDER BY b DESC LIMIT 2 OFFSET 1", "scan, filter, top n, projection")]
    [Arguments("WHERE s = 'y' OR a > 0 ORDER BY a LIMIT 4", "scan, filter, top n, projection")]
    [Arguments("ORDER BY a, b LIMIT 2", "scan, top n, projection")]
    [Arguments("ORDER BY s LIMIT 2", "scan, top n, projection")]
    [Arguments("ORDER BY s COLLATE nocase LIMIT 2", "none")]
    public async Task OrderedPlans(string clause, string operators)
    {
        var db = await SqlVectorizedFixture.CreateAsync(SqlVectorizedScan.Capacity + 1);
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT a, b, s FROM t {clause}", operators);
    }

    /// <summary>Checks pages around input and vector batch boundaries in either sort direction.</summary>
    /// <param name="rows">Number of input records.</param>
    /// <param name="descending">Whether to sort in descending order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(1, false)]
    [Arguments(2047, false)]
    [Arguments(2048, false)]
    [Arguments(2049, false)]
    [Arguments(5000, false)]
    [Arguments(5000, true)]
    public async Task IntegerPagesMatchRowEngine(int rows, bool descending)
    {
        const int batch = SqlVectorizedScan.Capacity;
        const int smallPage = 3;
        const int mediumPage = 17;
        const int largePage = 31;
        const int skip = 7;
        const int maximumRows = 5000;
        var db = await SqlVectorizedFixture.CreateAsync(rows);
        var direction = descending ? "DESC" : "ASC";
        foreach (var column in new[] { "a", "b", "k", "g" })
        {
            foreach (var (limit, offset) in new[]
            {
                (0, 0), (1, 0), (mediumPage, 0), (largePage, skip), (batch, 1), (smallPage, batch - 1), (smallPage, batch), (smallPage, maximumRows),
            })
            {
                var sql = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"SELECT a, b, k, g FROM t ORDER BY {column} {direction} LIMIT {limit} OFFSET {offset}");
                await AssertEquivalentAsync(db, sql);
            }
        }
    }

    /// <summary>Checks that equal and null keys retain input order when a page splits a tie.</summary>
    /// <param name="direction">Sort direction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ASC")]
    [Arguments("DESC")]
    public async Task TiedAndNullKeysKeepStablePages(string direction)
    {
        const int beyondLast = 8;
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k INTEGER, b BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (7, NULL, NULL), (2, 1, 9223372036854775807), (9, 1, 9223372036854775807), (4, NULL, NULL), (8, -1, -9223372036854775807), (1, 1, 9223372036854775807), (6, 0, 0)",
            CancellationToken.None);
        foreach (var column in new[] { "k", "b" })
        {
            foreach (var nulls in new[] { string.Empty, " NULLS FIRST", " NULLS LAST" })
            {
                for (var offset = 0; offset <= beyondLast; offset++)
                {
                    var sql = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"SELECT id, k, b FROM t ORDER BY {column} {direction}{nulls} LIMIT 2 OFFSET {offset}");
                    await AssertEquivalentAsync(db, sql);
                }
            }
        }
    }

    /// <summary>Checks successful typed results against both lowered execution modes.</summary>
    /// <param name="db">Input database.</param>
    /// <param name="sql">Ordered page query.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertEquivalentAsync(Database db, string sql)
    {
        var expected = await SqlVectorizedFixture.RunAsync(db, sql, false, VectorExecution.Vector);
        await Assert.That((sql, expected.StartsWith('!'))).IsEqualTo((sql, false));
        await Assert.That((sql, await SqlVectorizedFixture.RunAsync(db, sql, true, VectorExecution.Scalar))).IsEqualTo((sql, expected));
        await Assert.That((sql, await SqlVectorizedFixture.RunAsync(db, sql, true, VectorExecution.Vector))).IsEqualTo((sql, expected));
    }
}

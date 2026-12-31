// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that column selection keeps columns which a query reads without naming them.</summary>
public sealed class ParquetProjectionScopeTests
{
    /// <summary>Queries with implicit column reads agree with the same query on a table.</summary>
    /// <param name="query">Query with the source name t.</param>
    /// <param name="nested">Whether a struct column selects the nested planner.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a FROM t WHERE COLUMNS('^(b|c)') IS NOT NULL", false)]
    [Arguments("SELECT a FROM t WHERE COLUMNS(['b', 'c']) IS NOT NULL", false)]
    [Arguments("SELECT a FROM t WHERE COLUMNS('^(b|c)') IS NOT NULL", true)]
    [Arguments("SELECT a FROM t WHERE d = (SELECT max(d) FROM t)", false)]
    [Arguments("SELECT a FROM t WHERE a IN (SELECT a FROM t WHERE d > 2)", false)]
    [Arguments("SELECT a FROM t WHERE a IN (SELECT a FROM t WHERE d > 2)", true)]
    [Arguments("FROM t WHERE a > 1", false)]
    [Arguments("FROM t WHERE a > 1", true)]
    public async Task ImplicitColumnsAreRead(string query, bool nested)
    {
        using var root = new TransferRoot();
        var (type, value) = nested ? (", s STRUCT(x INTEGER)", ", {'x': 1}") : (string.Empty, string.Empty);
        _ = await root.ExecuteAsync($"CREATE TABLE t(a INTEGER, b VARCHAR, c VARCHAR, d DOUBLE{type})");
        _ = await root.ExecuteAsync($"INSERT INTO t VALUES (1, 'b1', 'x', 1.5{value}), (2, 'b2', 'y', 2.5{value}), (3, NULL, 'x', NULL{value})");
        _ = await root.ExecuteAsync("COPY t TO 't.parquet' (FORMAT parquet)");
        var expected = await root.Database.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        await Assert.That(expected.Length).IsGreaterThan(0);

        var file = query.Replace("FROM t", "FROM read_parquet('t.parquet')", StringComparison.Ordinal);
        await AssertRowsAsync(await root.Database.QueryFilesSqlAsync(file, CancellationToken.None).ToArrayAsync(), expected);

        await using var stream = File.OpenRead(root.Combine("t.parquet"));
        var bound = query.Replace("FROM t", "FROM read_parquet('input')", StringComparison.Ordinal);
        await AssertRowsAsync(await Parquet.QueryParquetAsync(stream, bound, CancellationToken.None).ToArrayAsync(), expected);
    }

    /// <summary>Compares the scalar columns of every row.</summary>
    /// <param name="actual">File rows.</param>
    /// <param name="expected">Table rows.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertRowsAsync(IReadOnlyDictionary<string, object?>[] actual, IReadOnlyDictionary<string, object?>[] expected)
    {
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index].Keys).IsEquivalentTo(expected[index].Keys);
            foreach (var name in new[] { "a", "b", "c", "d" })
            {
                await Assert.That(actual[index].GetValueOrDefault(name)).IsEqualTo(expected[index].GetValueOrDefault(name));
            }
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks frequency maps, bins and exact histogram keys.</summary>
public sealed class HistogramTests
{
    /// <summary>Second key.</summary>
    private const int Two = 2;

    /// <summary>Third key.</summary>
    private const int Three = 3;

    /// <summary>Fourth key.</summary>
    private const int Four = 4;

    /// <summary>Count for repeated values.</summary>
    private const ulong TwoCount = Two;

    /// <summary>Count for three missing keys.</summary>
    private const ulong ThreeCount = Three;

    /// <summary>Histogram result column.</summary>
    private const string Alias = "h";

    /// <summary>Checks sorted keys and unsigned counts.</summary>
    /// <param name="sql">Histogram expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT histogram(v) AS h FROM (VALUES (3),(1),(3),(NULL),(2)) t(v)")]
    [Arguments("SELECT list_histogram([3,1,3,NULL,2]) AS h")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Frequencies(string sql) => Check(sql, [1, Two, Three], [1UL, 1UL, TwoCount]);

    /// <summary>Sorts and deduplicates boundaries and retains empty bins.</summary>
    /// <param name="sql">Histogram query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT histogram(v,[4,2,2,0]) AS h FROM (VALUES (1),(2),(3),(7),(NULL)) t(v)")]
    [Arguments("SELECT list_aggregate([1,2,3,7,NULL],'histogram',[4,2,2,0]) AS h")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Bins(string sql) => Check(sql, [0, Two, Four, int.MaxValue], [0UL, TwoCount, 1UL, 1UL]);

    /// <summary>Exact matching does not count gaps in the next bin.</summary>
    /// <param name="sql">Histogram query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT histogram_exact(v,[4,2,2,0]) AS h FROM (VALUES (1),(2),(3),(7),(NULL)) t(v)")]
    [Arguments("SELECT list_aggregate([1,2,3,7,NULL],'histogram_exact',[4,2,2,0]) AS h")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Exact(string sql) => Check(sql, [0, Two, Four, int.MaxValue], [0UL, 1UL, 0UL, ThreeCount]);

    /// <summary>Preserves typed keys and overflow sentinels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeyTypes()
    {
        await Check("SELECT histogram(v,[CAST(2 AS BIGINT)]) AS h FROM (VALUES (CAST(1 AS BIGINT)),(CAST(3 AS BIGINT))) t(v)", [(long)Two, long.MaxValue], [1UL, 1UL]);
        await Check("SELECT histogram(v,[CAST(2 AS DOUBLE)]) AS h FROM (VALUES (CAST(1 AS DOUBLE)),(CAST(3 AS DOUBLE))) t(v)", [(double)Two, double.PositiveInfinity], [1UL, 1UL]);
        await Check("SELECT histogram_exact(v,['a','b']) AS h FROM (VALUES ('a'),('c')) t(v)", ["a", "b", string.Empty], [1UL, 0UL, 1UL]);
    }

    /// <summary>Exercises direct and named list aggregation with typed bounds.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListForms()
    {
        await Check("SELECT list_aggregate([1,1], 'histogram') AS h", [1], [TwoCount]);
        await Check("SELECT list_histogram_exact([1,3], [1]) AS h", [1, int.MaxValue], [1UL, 1UL]);
        await Check("SELECT histogram(i, [1]) AS h FROM range(3) t(i)", [1L, long.MaxValue], [TwoCount, 1UL]);
        await Check("SELECT histogram(i) AS h FROM range(2) t(i)", [0L, 1L], [1UL, 1UL]);
        await Check("SELECT histogram(1, []) AS h", [int.MaxValue], [1UL]);
    }

    /// <summary>Preserves fractional boundaries and promotes keys to a shared numeric type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericBoundaries()
    {
        const decimal fractional = 0.6M;
        const decimal maximum = 999999999999999999999999999.9M;
        await Check("SELECT histogram_exact(1,[0.6]) AS h", [fractional, maximum], [0UL, 1UL]);
        await Check("SELECT histogram(1,[2::BIGINT]) AS h", [(long)Two], [1UL]);
        await Check("SELECT histogram(1,[0.6,2]) AS h", [fractional, (decimal)Two], [0UL, 1UL]);
        await Check("SELECT histogram_exact(i,[1]) AS h FROM range(2) t(i)", [1L, long.MaxValue], [1UL, 1UL]);
    }

    /// <summary>Checks untyped inputs, expression keys, and generated boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicBins()
    {
        await Check("SELECT histogram(i, range(1,4,2)) AS h FROM range(4) t(i)", [1L, (long)Three], [TwoCount, TwoCount]);
        await Check("SELECT histogram(1+0,[1]) AS h", [1], [1UL]);
        await Check("SELECT histogram('a',[url_decode('%62')]) AS h", ["b"], [1UL]);
        await Check("SELECT list_aggregate([1::BIGINT], 'histogram', [2]) AS h", [(long)Two], [1UL]);
        await Check("SELECT list_aggregate(['a'], 'histogram', [2]) AS h", ["2", string.Empty], [0UL, 1UL]);
        const decimal first = 0.6M;
        const decimal second = 1.5M;
        const decimal third = 2.5M;
        await Check("SELECT list_aggregate([1,2], 'histogram', [0.6,1.5,2.5]) AS h", [first, second, third], [0UL, 1UL, 1UL]);
        await GroupingAssertions.CheckAsync("SELECT histogram(NULL,[1,2])", [[null]]);
    }

    /// <summary>Returns null for absent observations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Empty() => GroupingAssertions.CheckAsync(
        "SELECT list_histogram([]), list_histogram(NULL), list_histogram([NULL]), list_aggregate([], 'histogram',[1]), list_aggregate(NULL,'histogram_exact',[1])",
        [[null, null, null, null, null]]);

    /// <summary>Applies grouping, distinct and filter before counting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Modifiers()
    {
        const string nested = "SELECT histogram(DISTINCT [i % 2]) AS h FROM range(4) t(i)";
        var result = await new Database().Current.QuerySql(nested, CancellationToken.None).ToArrayAsync();
        var bins = (IReadOnlyList<KeyValuePair<object, object?>>)result[0][Alias]!;
        await Assert.That(bins.Count).IsEqualTo(Two);
        await Assert.That(bins[0].Value).IsEqualTo((object)1UL);
        await Assert.That(bins[1].Value).IsEqualTo((object)1UL);
        await Check("SELECT histogram(DISTINCT v) AS h FROM (VALUES (1),(1),(2)) t(v)", [1, Two], [1UL, 1UL]);
        await Check("SELECT histogram(v) FILTER (WHERE v > 1) AS h FROM (VALUES (1),(2),(2)) t(v)", [Two], [TwoCount]);
        const string sql = "SELECT g,histogram(v) AS h FROM (VALUES ('a',1),('a',1),('b',2)) t(g,v) GROUP BY g ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(((IReadOnlyList<KeyValuePair<object, object?>>)rows[0][Alias]!)[0].Value).IsEqualTo((object)TwoCount);
        await Assert.That(((IReadOnlyList<KeyValuePair<object, object?>>)rows[1][Alias]!)[0].Value).IsEqualTo((object)1UL);
    }

    /// <summary>Computes each ordered window frame independently.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Window()
    {
        const string sql = "SELECT histogram(v) OVER (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS h FROM (VALUES (1,1),(2,2),(3,2)) t(id,v) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
        await Assert.That(((IReadOnlyList<KeyValuePair<object, object?>>)rows[0][Alias]!)[0].Value).IsEqualTo((object)1UL);
        await Assert.That(((IReadOnlyList<KeyValuePair<object, object?>>)rows[Two][Alias]!)[0].Value).IsEqualTo((object)TwoCount);
    }

    /// <summary>Rejects unsupported signatures.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT histogram()")]
    [Arguments("SELECT histogram(1,[2],[3])")]
    [Arguments("SELECT histogram_exact(1)")]
    [Arguments("SELECT histogram(1,2)")]
    [Arguments("SELECT histogram(1, []::DATE[])")]
    [Arguments("SELECT histogram_exact([1], [1])")]
    [Arguments("SELECT list_aggregate([1], 'histogram', ['bad'])")]
    [Arguments("SELECT histogram(1, [NULL])")]
    [Arguments("SELECT histogram(1, ['bad'])")]
    [Arguments("SELECT histogram(1, NULL)")]
    [Arguments("SELECT histogram_exact(2,[1,2147483647])")]
    [Arguments("SELECT list_histogram([1],[2])")]
    [Arguments("SELECT list_aggregate([1],'histogram_exact')")]
    [Arguments("SELECT list_aggregate([1],'histogram',[2],[3])")]
    public async Task Invalid(string sql) => await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Checks sorted SQL map entries and unsigned count representations.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="keys">Expected ordered keys.</param>
    /// <param name="counts">Expected counts.</param>
    /// <returns>Verification completion.</returns>
    private static async Task Check(string sql, object[] keys, ulong[] counts)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Alias] is IReadOnlyList<KeyValuePair<object, object?>>).IsTrue();
        var map = (IReadOnlyList<KeyValuePair<object, object?>>)row[Alias]!;
        await Assert.That(map.Count).IsEqualTo(keys.Length);
        var index = 0;
        foreach (var item in map)
        {
            await Assert.That(item.Key).IsEqualTo(keys[index]);
            await Assert.That(item.Value is ulong).IsTrue();
            await Assert.That(item.Value).IsEqualTo((object)counts[index]);
            index++;
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer series whose arguments depend on an outer row.</summary>
public sealed class SqlInferredSeriesIntegerTests
{
    /// <summary>Exclusive series function name.</summary>
    private const string Range = "range";

    /// <summary>Second input identifier.</summary>
    private const int SecondInput = 2;

    /// <summary>Second generated position or value.</summary>
    private const long Second = 2L;

    /// <summary>Third generated position or value.</summary>
    private const long Third = 3L;

    /// <summary>Fourth generated value.</summary>
    private const long Fourth = 4L;

    /// <summary>Reevaluates all three arguments per input and resets ordinality.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CorrelatedArguments()
    {
        const string source = " FROM (VALUES (1,1,3,1),(2,4,0,-2)) t(n,a,b,s) ";
        await GroupingAssertions.CheckAsync(
            $"SELECT t.n,g.i,g.p{source}CROSS JOIN generate_series(t.a,t.b,t.s) WITH ORDINALITY g(i,p) ORDER BY t.n,g.p",
            [[1, 1L, 1L], [1, Second, Second], [1, Third, Third], [SecondInput, Fourth, 1L], [SecondInput, Second, Second], [SecondInput, 0L, Third]]);
        await GroupingAssertions.CheckAsync(
            $"SELECT t.n,g.i,g.p{source}CROSS JOIN range(t.a,t.b,t.s) WITH ORDINALITY g(i,p) ORDER BY t.n,g.p",
            [[1, 1L, 1L], [1, Second, Second], [SecondInput, Fourth, 1L], [SecondInput, Second, Second]]);
    }

    /// <summary>Uses outer arithmetic in each argument.</summary>
    /// <param name="function">Series function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("generate_series")]
    [Arguments(Range)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ArithmeticArguments(string function) => GroupingAssertions.CheckAsync(
        $"SELECT g.i FROM (VALUES (1,3,1)) t(a,b,s) CROSS JOIN {function}(t.a+1,t.b+1,t.s+1) g(i) ORDER BY g.i",
        function == Range ? [[Second]] : [[Second], [Fourth]]);

    /// <summary>Null steps produce no rows while preserving the left row.</summary>
    /// <param name="function">Series function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("generate_series")]
    [Arguments(Range)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NullStep(string function) => GroupingAssertions.CheckAsync(
        $"SELECT t.n,g.i,g.p FROM (VALUES (1,1),(2,NULL)) t(n,s) LEFT JOIN {function}(1,2,t.s) WITH ORDINALITY g(i,p) ON TRUE ORDER BY t.n,g.p",
        function == Range ? [[1, 1L, 1L], [SecondInput, null, null]] : [[1, 1L, 1L], [1, Second, Second], [SecondInput, null, null]]);

    /// <summary>Stops safely at both signed 64-bit boundaries.</summary>
    /// <param name="function">Series function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("generate_series")]
    [Arguments(Range)]
    public async Task LongBoundaries(string function)
    {
        var sql = "SELECT g.i FROM (VALUES (CAST('9223372036854775806' AS BIGINT),CAST('9223372036854775807' AS BIGINT),CAST(1 AS BIGINT))) t(a,b,s) "
            + $"CROSS JOIN {function}(t.a,t.b,t.s) g(i) ORDER BY g.i";
        await GroupingAssertions.CheckAsync(sql, function == Range ? [[long.MaxValue - 1]] : [[long.MaxValue - 1], [long.MaxValue]]);
        sql = "SELECT g.i FROM (VALUES (CAST('-9223372036854775807' AS BIGINT),CAST('-9223372036854775808' AS BIGINT),CAST(-1 AS BIGINT))) t(a,b,s) "
            + $"CROSS JOIN {function}(t.a,t.b,t.s) g(i) ORDER BY g.i DESC";
        await GroupingAssertions.CheckAsync(sql, function == Range ? [[long.MinValue + 1]] : [[long.MinValue + 1], [long.MinValue]]);
    }

    /// <summary>Reads one term from a large dependent scan under its default column name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultNameAndEarlyDisposal()
    {
        const string query = "SELECT g.range FROM (VALUES (1,1000000,1)) t(a,b,s) CROSS JOIN range(t.a,t.b,t.s) g";
        var row = await new Database().Current.QuerySql(query, CancellationToken.None).FirstAsync();
        await Assert.That(row[Range]).IsEqualTo(1L);
    }

    /// <summary>Rejects unsigned arguments outside the signed series domain.</summary>
    /// <param name="function">Series function.</param>
    /// <param name="arguments">Dependent argument expressions.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("generate_series", "t.u,1,1")]
    [Arguments("generate_series", "1,t.u,1")]
    [Arguments("generate_series", "1,2,t.u")]
    [Arguments(Range, "t.u,1,1")]
    [Arguments(Range, "1,t.u,1")]
    [Arguments(Range, "1,2,t.u")]
    public async Task RejectsOversizedUnsignedArgument(string function, string arguments) =>
        await Assert.That(async () => await new Database().Current.QuerySql(
            $"SELECT g.i FROM (VALUES (CAST('18446744073709551615' AS UBIGINT))) t(u) CROSS JOIN {function}({arguments}) g(i)",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}

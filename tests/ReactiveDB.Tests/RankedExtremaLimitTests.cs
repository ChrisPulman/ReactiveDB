// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks binding and limits of ranked MIN and MAX aggregates.</summary>
public sealed class RankedExtremaLimitTests
{
    /// <summary>MIN and MAX overload names.</summary>
    private static readonly string[] Functions = ["min", "max"];

    /// <summary>Nested commas retain scalar semantics unless a separate count follows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedCommas()
    {
        const string sql = "SELECT min(coalesce(v, 1)) AS lo, max(coalesce(v, 1), 1)[1] AS hi FROM (VALUES (NULL), (3)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int largest = 3;
        await Assert.That(row["lo"]).IsEqualTo(1);
        await Assert.That(row["hi"]).IsEqualTo(largest);
    }

    /// <summary>Rejects invalid arity and limits before evaluating source rows.</summary>
    /// <param name="arguments">Invalid aggregate arguments.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("v, 1, 2")]
    [Arguments("v, 0")]
    [Arguments("v, -1")]
    [Arguments("v, 1.5")]
    [Arguments("v, NULL")]
    [Arguments("v, n")]
    [Arguments("v, '2'")]
    [Arguments("v, TRUE")]
    [Arguments("v, 2147483648")]
    [Arguments("v, 2147483647 + 1")]
    public async Task InvalidLimitsAndArity(string arguments)
    {
        foreach (var function in Functions)
        {
            var sql = $"SELECT {function}({arguments}) FROM (VALUES (1, 2), (3, 1)) t(v, n)";
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Checks limits before passing expressions to the scalar binder.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundedExpressions()
    {
        const int excessiveLength = 4097;
        const int excessiveDepth = 65;
        string[] invalid = [" ", "1)", "(1", new string('1', excessiveLength), $"{new string('(', excessiveDepth)}1{new string(')', excessiveDepth)}", "1 // 0", "1 / 2", "random()"];
        foreach (var text in invalid)
        {
            await Assert.That(() => SqlExtremaLimit.Parse(text)).Throws<FormatException>();
        }
    }

    /// <summary>Checks wide integers before narrowing them to the result count.</summary>
    /// <param name="type">Integral cast target.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("HUGEINT")]
    [Arguments("UHUGEINT")]
    [Arguments("BIGNUM")]
    public async Task WideIntegers(string type)
    {
        const int expected = 2;
        await Assert.That(SqlExtremaLimit.Parse($"CAST(2 AS {type})")).IsEqualTo(expected);
    }

    /// <summary>Accepts positive folded integer expressions and a limit larger than the input.</summary>
    /// <param name="limit">Constant limit expression.</param>
    /// <param name="length">Expected number of results.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1 + 1", 2L)]
    [Arguments("CAST(2 AS BIGINT)", 2L)]
    [Arguments("2147483647", 3L)]
    public async Task PositiveConstantLimits(string limit, long length)
    {
        var sql = $"SELECT min(v, {limit})[1] AS low, min(v, {limit})[2] AS next_low, "
            + $"max(v, {limit})[1] AS high, max(v, {limit})[2] AS next_high, "
            + $"len(min(v, {limit})) AS min_count, len(max(v, {limit})) AS max_count FROM (VALUES (3), (1), (2)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int middle = 2;
        const int highest = 3;
        await Assert.That(row["low"]).IsEqualTo(1);
        await Assert.That(row["next_low"]).IsEqualTo(middle);
        await Assert.That(row["high"]).IsEqualTo(highest);
        await Assert.That(row["next_high"]).IsEqualTo(middle);
        await Assert.That(row["min_count"]).IsEqualTo(length);
        await Assert.That(row["max_count"]).IsEqualTo(length);
    }
}

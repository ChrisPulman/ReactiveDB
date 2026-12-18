// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact decimal averages.</summary>
public sealed class DecimalAverageTests
{
    /// <summary>Two observations.</summary>
    private const int PairCount = 2;

    /// <summary>Three observations.</summary>
    private const int TripleCount = 3;

    /// <summary>Expected decimal result.</summary>
    private const decimal Two = 2.00M;

    /// <summary>Scale-zero input.</summary>
    private const decimal IntegerTwo = 2M;

    /// <summary>Expected decimal result.</summary>
    private const decimal PromotedAverage = 17014118346046923173168730372M;

    /// <summary>Expected decimal result.</summary>
    private const decimal Thirds = 1.33M;

    /// <summary>Expected decimal result.</summary>
    private const decimal RoundedPair = 1.02M;

    /// <summary>Expected decimal result.</summary>
    private const decimal WindowPair = 1.52M;

    /// <summary>Checks both midpoint signs and non-null counts.</summary>
    /// <param name="values">Input rows.</param>
    /// <param name="expected">Expected formatted decimal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("(1.00),(1.05),(NULL)", "1.02")]
    [Arguments("(-1.00),(-1.05)", "-1.02")]
    [Arguments("(1.01),(1.02)", "1.02")]
    [Arguments("(-1.01),(-1.02)", "-1.02")]
    [Arguments("(1.00),(1.01),(1.01)", "1.01")]
    [Arguments("('9999999999999999999999999999'::DECIMAL(28,0)),('9999999999999999999999999999'::DECIMAL(28,0))", "9999999999999999999999999999")]
    public async Task Exact(string values, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT decimal_average(v) AS n FROM (VALUES {values}) t(v)", CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsTypeOf<decimal>();
        await Assert.That(((decimal)row["n"]!).ToString(System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(expected);
    }

    /// <summary>Empty and null inputs have no average.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Empty() => GroupingAssertions.CheckAsync("SELECT decimal_average(v) FROM (VALUES (NULL)) t(v)", [[null]]);

    /// <summary>Checks grouping and recomputed sliding windows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Contexts()
    {
        await GroupingAssertions.CheckAsync("SELECT g, decimal_average(v) FROM (VALUES ('a',1.00),('a',1.05),('b',2.00)) t(g,v) GROUP BY g ORDER BY g", [["a", RoundedPair], ["b", Two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT decimal_average(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW)"
            + " FROM (VALUES (1,1.00),(2,1.05),(3,2.00)) t(i,v)", [[1.00M], [RoundedPair], [WindowPair]]);
    }

    /// <summary>Validates invalid arguments and zero observations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var maximum = new SqlDecimalAverage();
        maximum.Add(decimal.MaxValue);
        maximum.Add(decimal.MaxValue);
        await Assert.That(maximum.Result(PairCount)).IsEqualTo(decimal.MaxValue);
        var state = new SqlDecimalAverage();
        await Assert.That(() => state.Add(1)).Throws<ArgumentException>();
        await Assert.That(() => state.Add(null!)).Throws<ArgumentException>();
        await Assert.That(() => state.Result(0)).Throws<ArgumentOutOfRangeException>();
        state.Add(1M);
        state.Add(IntegerTwo);
        await Assert.That(state.Result(PairCount)).IsEqualTo(Two);
        state.Add(1.00M);
        await Assert.That(state.Result(TripleCount)).IsEqualTo(Thirds);
        state.Add(0M);
        await Assert.That(state.Result(TripleCount)).IsEqualTo(Thirds);
    }

    /// <summary>Exercises promotion for a sum representing billions of decimal coefficients.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PromotedSum()
    {
        const long observations = 10_000_000_000L;
        var state = new SqlDecimalAverage();
        state.Add(0M);
        state.AddCoefficient(Int128.MaxValue, 0);
        state.Add(1M);
        state.Add(0M);
        await Assert.That(state.Result(observations)).IsEqualTo(PromotedAverage);
    }
}

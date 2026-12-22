// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed reduction instrumentation and independent enumeration state.</summary>
public sealed class ComputedReductionEnumerationTests
{
    /// <summary>Two full batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Measured executions used to check instrumentation resets.</summary>
    private const int RepetitionCount = 2;

    /// <summary>Query sharing arithmetic between multiple reduction arguments.</summary>
    private const string Query = "SELECT SUM(a + 1) AS total, COUNT(DISTINCT a + 1) AS distinct_count, AVG(d * 2) AS mean FROM t";

    /// <summary>Expected operators for computed global reductions.</summary>
    private const string Operators = "scan, computed input, aggregate";

    /// <summary>Reports source batches and result counts independently for each measured execution.</summary>
    /// <param name="count">Input row count.</param>
    /// <param name="query">Reduction query.</param>
    /// <param name="operators">Expected operators.</param>
    /// <param name="batches">Expected input batches.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0, Query, Operators, "0")]
    [Arguments(RecordCount, Query, Operators, "3")]
    [Arguments(RecordCount, "SELECT SUM(a + 1) FROM t WHERE g > 99", "scan, filter, computed input, aggregate", "3")]
    [Arguments(RecordCount, "SELECT SUM(a + 1) FILTER (WHERE g = 1) FROM t", "scan, aggregate filter, computed input, aggregate", "3")]
    public async Task ExplainReportsComputedReduction(int count, string query, string operators, string batches)
    {
        var database = await SqlVectorizedFixture.CreateAsync(count);
        var equivalent = await SqlVectorizedFixture.AssertEquivalentAsync(database, query, operators);
        await Assert.That(equivalent.StartsWith('!')).IsFalse();
        for (var repetition = 0; repetition < RepetitionCount; repetition++)
        {
            var rows = await database.Current.QuerySql($"EXPLAIN ANALYZE {query}", CancellationToken.None).ToArrayAsync();
            await Assert.That(Value(rows, SqlVectorizedFixture.Vectorized)).IsEqualTo(operators);
            await Assert.That(Value(rows, "vectorized_batches")).IsEqualTo(batches);
            await Assert.That(Value(rows, "actual_rows")).IsEqualTo("1");
            await Assert.That(Value(rows, "source_rows")).IsEqualTo(count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Repeated and overlapping enumerations of one bound query retain independent accumulators.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RepeatedAndConcurrentEnumerationsAreIndependent()
    {
        var database = await SqlVectorizedFixture.CreateAsync(RecordCount);
        var equivalent = await SqlVectorizedFixture.AssertEquivalentAsync(database, Query, Operators);
        await Assert.That(equivalent.StartsWith('!')).IsFalse();
        var sequence = database.Current.QuerySql(Query, CancellationToken.None);
        var expected = await sequence.SingleAsync();
        var repeated = await sequence.SingleAsync();
        var first = Task.Run(async () => await sequence.SingleAsync());
        var second = Task.Run(async () => await sequence.SingleAsync());
        var concurrent = await Task.WhenAll(first, second);
        foreach (var column in expected.Keys)
        {
            await Assert.That(repeated[column]).IsEqualTo(expected[column]);
            foreach (var row in concurrent)
            {
                await Assert.That(row[column]).IsEqualTo(expected[column]);
            }
        }
    }

    /// <summary>Finds an instrumentation field from one execution.</summary>
    /// <param name="rows">EXPLAIN rows.</param>
    /// <param name="key">Instrumentation key.</param>
    /// <returns>The field value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? Value(IReadOnlyDictionary<string, object?>[] rows, string key) =>
        Array.Find(rows, row => Equals(row["explain_key"], key))?["explain_value"];
}

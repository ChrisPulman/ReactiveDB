// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions.Enums;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL set lowering and promotion across borrowed integer batch boundaries.</summary>
public sealed class SqlIntegerSetBatchLoweringTests
{
    /// <summary>Two full blocks followed by a partial block.</summary>
    private const int Count = 4099;

    /// <summary>Width eligible for an inline pair key.</summary>
    private const int PairWidth = 2;

    /// <summary>Period between null input keys.</summary>
    private const int NullPeriod = 7;

    /// <summary>Distinct non-null right input values.</summary>
    private const int RightKeys = 5;

    /// <summary>Distinct non-null left input values.</summary>
    private const int LeftKeys = 9;

    /// <summary>Checks all six SQL forms with singleton, pair and wide nullable keys.</summary>
    /// <param name="operation">SQL set syntax.</param>
    /// <param name="width">Projected integer key width.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION", 1)]
    [Arguments("UNION", 2)]
    [Arguments("UNION", 3)]
    [Arguments("UNION ALL", 1)]
    [Arguments("UNION ALL", 2)]
    [Arguments("UNION ALL", 3)]
    [Arguments("INTERSECT", 1)]
    [Arguments("INTERSECT", 2)]
    [Arguments("INTERSECT", 3)]
    [Arguments("INTERSECT ALL", 1)]
    [Arguments("INTERSECT ALL", 2)]
    [Arguments("INTERSECT ALL", 3)]
    [Arguments("EXCEPT", 1)]
    [Arguments("EXCEPT", 2)]
    [Arguments("EXCEPT", 3)]
    [Arguments("EXCEPT ALL", 1)]
    [Arguments("EXCEPT ALL", 2)]
    [Arguments("EXCEPT ALL", 3)]
    public async Task SqlFormsMatchRowsAcrossFilteredTails(string operation, int width)
    {
        var db = await SqlVectorizedFixture.CreateAsync(Count);
        var projection = width switch { 1 => "a AS x", PairWidth => "a AS x, k AS y", _ => "a AS x, k AS y, n AS z" };
        var sql = $"SELECT {projection} FROM t WHERE a <> 7 {operation} SELECT {projection} FROM t WHERE k <> 2";
        var expected = await SqlVectorizedFixture.RunAsync(db, sql, false, VectorExecution.Vector);
        await Assert.That(await SqlVectorizedFixture.RunAsync(db, sql, true, VectorExecution.Scalar)).IsEqualTo(expected);
        await Assert.That(await SqlVectorizedFixture.RunAsync(db, sql, true, VectorExecution.Vector)).IsEqualTo(expected);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {sql}", "set_execution"))
            .IsEqualTo(operation == "UNION ALL" ? "streaming concatenation" : "integer batch");
    }

    /// <summary>Runtime promotion transfers remaining counts after complete integer batches.</summary>
    /// <param name="operation">SQL operation.</param>
    /// <param name="width">Key width.</param>
    /// <param name="promoteRight">Whether the right input changes runtime type first.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION", 1, false)]
    [Arguments("UNION", 1, true)]
    [Arguments("UNION", 2, false)]
    [Arguments("UNION", 2, true)]
    [Arguments("UNION", 3, false)]
    [Arguments("UNION", 3, true)]
    [Arguments("UNION ALL", 1, false)]
    [Arguments("UNION ALL", 1, true)]
    [Arguments("UNION ALL", 2, false)]
    [Arguments("UNION ALL", 2, true)]
    [Arguments("UNION ALL", 3, false)]
    [Arguments("UNION ALL", 3, true)]
    [Arguments("INTERSECT", 1, false)]
    [Arguments("INTERSECT", 1, true)]
    [Arguments("INTERSECT", 2, false)]
    [Arguments("INTERSECT", 2, true)]
    [Arguments("INTERSECT", 3, false)]
    [Arguments("INTERSECT", 3, true)]
    [Arguments("INTERSECT ALL", 1, false)]
    [Arguments("INTERSECT ALL", 1, true)]
    [Arguments("INTERSECT ALL", 2, false)]
    [Arguments("INTERSECT ALL", 2, true)]
    [Arguments("INTERSECT ALL", 3, false)]
    [Arguments("INTERSECT ALL", 3, true)]
    [Arguments("EXCEPT", 1, false)]
    [Arguments("EXCEPT", 1, true)]
    [Arguments("EXCEPT", 2, false)]
    [Arguments("EXCEPT", 2, true)]
    [Arguments("EXCEPT", 3, false)]
    [Arguments("EXCEPT", 3, true)]
    [Arguments("EXCEPT ALL", 1, false)]
    [Arguments("EXCEPT ALL", 1, true)]
    [Arguments("EXCEPT ALL", 2, false)]
    [Arguments("EXCEPT ALL", 2, true)]
    [Arguments("EXCEPT ALL", 3, false)]
    [Arguments("EXCEPT ALL", 3, true)]
    public async Task RuntimePromotionRetainsCountsAndOriginalRows(string operation, int width, bool promoteRight)
    {
        var names = new string[width];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = $"k{index}";
        }

        var left = Rows(names, false, true);
        var right = Rows(names, true, promoteRight);
        var kind = SqlIntegerSet.Resolve(operation, operation.Contains("ALL", StringComparison.Ordinal));
        var comparer = new SqlSet.RowComparer(names);
        var expected = await SqlIntegerSet.Execute(left.ToAsyncEnumerable(), right.ToAsyncEnumerable(), names, kind, comparer, CancellationToken.None).ToArrayAsync();
        var actual = await SqlIntegerSetBatch.Execute(left.ToAsyncEnumerable(), right.ToAsyncEnumerable(), names, kind, comparer, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>Rejects cancellation before reading operands and accepts two empty operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyOperandsAndCancellation()
    {
        var empty = AsyncEnumerable.Empty<Row>();
        var comparer = new SqlSet.RowComparer(["k"]);
        using var statement = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var result = await SqlIntegerSetBatch.Execute(empty, empty, ["k"], IntegerSetOperation.Union, comparer, statement.Token).ToArrayAsync(enumeration.Token);
        await Assert.That(result.Length).IsEqualTo(0);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await SqlIntegerSetBatch.Execute(empty, empty, ["k"], IntegerSetOperation.Union, comparer, cancellation.Token).ToArrayAsync())
            .Throws<OperationCanceledException>();
    }

    /// <summary>Releases borrowed payloads when the consumer stops during a selected batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerUnionCanStopInsideBatch()
    {
        var database = new Database();
        const string sql = "SELECT CAST(i AS INTEGER) AS v FROM range(4) t(i) UNION SELECT CAST(0 AS INTEGER) AS v";
        var first = await database.Current.QuerySql(sql, default).FirstAsync();
        await Assert.That(first["v"]).IsEqualTo(0);
    }

    /// <summary>Integer unions with a row cap return the earlier row before encountering a new key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnionRejectsNewKeyAtCapacity()
    {
        var database = new Database();
        const string sql = "SELECT CAST(1 AS INTEGER) AS v UNION SELECT CAST(2 AS INTEGER) AS v";
        _ = await database.ExecuteSqlAsync("SET buffer_max_rows = 1", default);
        var first = await database.Current.QuerySql(sql, default).FirstAsync();
        await Assert.That(first["v"]).IsEqualTo(1);
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, default).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("buffer_max_rows");
    }

    /// <summary>Produces nullable duplicate keys and a late value requiring general SQL equality.</summary>
    /// <param name="names">Key names.</param>
    /// <param name="right">Whether this is the right operand.</param>
    /// <param name="promote">Whether the final row changes runtime type.</param>
    /// <returns>Stable row instances for ownership assertions.</returns>
    private static Row[] Rows(string[] names, bool right, bool promote)
    {
        var rows = new Row[Count];
        for (var index = 0; index < Count; index++)
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                object? value = index % NullPeriod == 0 ? null : index % (right ? RightKeys : LeftKeys);
                if (promote && index == Count - 1)
                {
                    value = 1L;
                }

                row.Add(name, value);
            }

            rows[index] = row;
        }

        return rows;
    }
}

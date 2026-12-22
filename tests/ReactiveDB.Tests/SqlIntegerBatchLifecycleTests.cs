// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises the lifetime of integer arithmetic projection batches.</summary>
public sealed class SqlIntegerBatchLifecycleTests
{
    /// <summary>Projected repeated value.</summary>
    private const string RepeatedColumn = "repeated";

    /// <summary>Projected multiplied value.</summary>
    private const string MultipliedColumn = "multiplied";

    /// <summary>Projected subtracted value.</summary>
    private const string SubtractedColumn = "subtracted";

    /// <summary>Projected added value.</summary>
    private const string AddedColumn = "added";

    /// <summary>Two full batches and a partial tail.</summary>
    private const int RowCount = (SqlVectorizedScan.Capacity * 2) + 3;

    /// <summary>Nullable integer operands, all supported arithmetic operations and repeated output.</summary>
    private const string Query = "SELECT a, k, a + k AS added, a - k AS subtracted, a * k AS multiplied, a + k AS repeated FROM t";

    /// <summary>Interleaved enumerations keep their results independent across batch reuse.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OverlappingEnumerationsRetainRows()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RowCount);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {Query}", SqlVectorizedFixture.Vectorized)).IsEqualTo("scan, computed projection");
        var expected = await db.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        var query = db.Current.QuerySql(Query, CancellationToken.None);
        await using var first = query.GetAsyncEnumerator();
        await using var second = query.GetAsyncEnumerator();
        var firstRows = new List<IReadOnlyDictionary<string, object?>>(RowCount);
        var secondRows = new List<IReadOnlyDictionary<string, object?>>(RowCount);

        for (var index = 0; index <= SqlVectorizedScan.Capacity; index++)
        {
            await Assert.That(await first.MoveNextAsync()).IsTrue();
            firstRows.Add(first.Current);
        }

        await Assert.That(await second.MoveNextAsync()).IsTrue();
        secondRows.Add(second.Current);
        while (await first.MoveNextAsync())
        {
            firstRows.Add(first.Current);
        }

        while (await second.MoveNextAsync())
        {
            secondRows.Add(second.Current);
        }

        await Assert.That(firstRows.Count).IsEqualTo(RowCount);
        await Assert.That(secondRows.Count).IsEqualTo(RowCount);
        await Assert.That(ReferenceEquals(firstRows[0], secondRows[0])).IsFalse();
        await AssertRowsEqual(expected, firstRows);
        await AssertRowsEqual(expected, secondRows);
    }

    /// <summary>Cancellation at a batch boundary releases resources and leaves the query reusable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationAtBoundaryPermitsReenumeration()
    {
        var db = await SqlVectorizedFixture.CreateAsync(RowCount);
        var expected = await db.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        using var cancellation = new CancellationTokenSource();
        var cancelledQuery = db.Current.QuerySql(Query, cancellation.Token);
        IReadOnlyDictionary<string, object?> retained;
        await using (var iterator = cancelledQuery.GetAsyncEnumerator())
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            retained = iterator.Current;
            for (var index = 1; index < SqlVectorizedScan.Capacity; index++)
            {
                await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            }

            await cancellation.CancelAsync();
            await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        var query = db.Current.QuerySql(Query, CancellationToken.None);
        var first = await query.ToArrayAsync();
        var second = await query.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(RowCount);
        await Assert.That(second.Length).IsEqualTo(RowCount);
        await AssertRowsEqual(expected, first);
        await AssertRowsEqual(expected, second);
        await Assert.That((retained[AddedColumn], retained[SubtractedColumn], retained[MultipliedColumn], retained[RepeatedColumn]))
            .IsEqualTo((expected[0][AddedColumn], expected[0][SubtractedColumn], expected[0][MultipliedColumn], expected[0][RepeatedColumn]));
    }

    /// <summary>Checks every projected value, including nulls, against the retained baseline.</summary>
    /// <param name="expected">Baseline rows.</param>
    /// <param name="actual">Rows to compare.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRowsEqual(IReadOnlyDictionary<string, object?>[] expected, IReadOnlyList<IReadOnlyDictionary<string, object?>> actual)
    {
        await Assert.That(actual.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            var row = expected[index];
            await Assert.That((actual[index]["a"], actual[index]["k"], actual[index][AddedColumn], actual[index][SubtractedColumn], actual[index][MultipliedColumn], actual[index][RepeatedColumn]))
                .IsEqualTo((row["a"], row["k"], row[AddedColumn], row[SubtractedColumn], row[MultipliedColumn], row[RepeatedColumn]));
        }
    }
}

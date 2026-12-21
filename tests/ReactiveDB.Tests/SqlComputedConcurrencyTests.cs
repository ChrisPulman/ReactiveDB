// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ownership of computed rows while executions overlap.</summary>
public sealed class SqlComputedConcurrencyTests
{
    /// <summary>Fixture divisor.</summary>
    private const int Divisor = 2;

    /// <summary>Fixture factor.</summary>
    private const double Factor = 1.5;

    /// <summary>Two complete batches and a partial tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>First record in the second batch.</summary>
    private const int BatchBoundary = 2048;

    /// <summary>Computed projection with repeated outputs and a direct column.</summary>
    private const string Query = "SELECT a, d + a AS total, d + a AS again FROM t";

    /// <summary>Interleaved enumerations retain independent rows after either cursor advances and disposes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task OverlappingEnumerationsRetainOwnedRows()
    {
        var db = await SqlVectorizedFixture.CreateAsync(1);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {Query}", SqlVectorizedFixture.Vectorized)).IsEqualTo("scan, computed projection");

        var layout = new SqlLayout("a INTEGER, d DOUBLE");
        var records = new SqlRecord[RecordCount];
        for (var index = 0; index < records.Length; index++)
        {
            records[index] = layout.Build([index, (double)index / Divisor], index);
        }

        var rows = SqlExtensions.Bind(records.ToAsyncEnumerable(), SqlGrammar.Parse(Query), layout.Selectors, CancellationToken.None, scan: (layout, false)).Rows;
        await using var first = rows.GetAsyncEnumerator();
        await using var second = rows.GetAsyncEnumerator();
        var firstRows = new List<IReadOnlyDictionary<string, object?>>(RecordCount);
        var secondRows = new List<IReadOnlyDictionary<string, object?>>(RecordCount);

        // Keep both scans live, with one in the next batch while the other retains its first batch.
        for (var index = 0; index <= BatchBoundary; index++)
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

        await Assert.That(firstRows.Count).IsEqualTo(RecordCount);
        await Assert.That(secondRows.Count).IsEqualTo(RecordCount);
        await Assert.That(ReferenceEquals(firstRows[0], secondRows[0])).IsFalse();
        await Assert.That(ReferenceEquals(firstRows[0], firstRows[BatchBoundary])).IsFalse();
        for (var index = 0; index < RecordCount; index++)
        {
            var expected = index * Factor;
            await Assert.That((firstRows[index]["a"], firstRows[index]["total"], firstRows[index]["again"]))
                .IsEqualTo(((object?)index, (object?)expected, (object?)expected));
            await Assert.That((secondRows[index]["a"], secondRows[index]["total"], secondRows[index]["again"]))
                .IsEqualTo(((object?)index, (object?)expected, (object?)expected));
        }
    }
}

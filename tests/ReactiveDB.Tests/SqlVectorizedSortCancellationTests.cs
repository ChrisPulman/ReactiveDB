// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and reuse of a vectorized full sort.</summary>
public sealed class SqlVectorizedSortCancellationTests
{
    /// <summary>Number of records spanning two scan batches.</summary>
    private const int RecordCount = SqlVectorizedScan.Capacity * 2;

    /// <summary>Cancellation point inside the second scan batch.</summary>
    private const int CancelAt = SqlVectorizedScan.Capacity + CancellationBatchOffset;

    /// <summary>Number of records read into the second batch before cancellation.</summary>
    private const int CancellationBatchOffset = 10;

    /// <summary>Number of distinct primary ordering keys.</summary>
    private const int KeyCount = 17;

    /// <summary>Incomplete selector maps cannot bind the requested order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingSortColumnsFailBinding()
    {
        var layout = new SqlLayout("a INTEGER");
        var columns = new Dictionary<string, Func<SqlRecord, object?>>(layout.Selectors, StringComparer.OrdinalIgnoreCase);
        var plan = new SqlVectorizedPlan(layout, VectorExecution.Vector);
        var missing = new SqlOrder("missing", false, false);
        await Assert.That(plan.BindOrder([missing], columns, false, false)).IsFalse();
        await Assert.That(plan.BindOrder([new("a", false, false), missing], columns, false, false)).IsFalse();
    }

    /// <summary>A canceled full sort disposes its source and the same plan can sort a fresh enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullSortCanRetryAfterMidScanCancellation()
    {
        var layout = new SqlLayout("a INTEGER, b INTEGER");
        var records = new SqlRecord[RecordCount];
        for (var index = 0; index < records.Length; index++)
        {
            records[index] = layout.Build([index % KeyCount, RecordCount - index], index);
        }

        var plan = new SqlVectorizedPlan(layout, VectorExecution.Vector);
        var columns = new Dictionary<string, Func<SqlRecord, object?>>(layout.Selectors, StringComparer.OrdinalIgnoreCase);
        SqlOrder[] order = [new("a", false, false), new("b", true, false)];
        await Assert.That(plan.BindOrder(order, columns, fullSort: true, withTies: false)).IsTrue();

        using var cancellation = new CancellationTokenSource();
        var pulled = 0;
        var disposed = 0;
        var source = Pull();
        await Assert.That(async () => await plan.OrderedScanAsync(source, int.MaxValue, 0, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(pulled).IsEqualTo(CancelAt);
        await Assert.That(disposed).IsEqualTo(1);

        pulled = 0;
        var actual = await plan.OrderedScanAsync(source, int.MaxValue, 0, CancellationToken.None);
        await Assert.That(pulled).IsEqualTo(RecordCount);
        const int enumerations = 2;
        await Assert.That(disposed).IsEqualTo(enumerations);
        await Assert.That(actual.Length).IsEqualTo(RecordCount);
        var output = 0;
        for (var group = 0; group < KeyCount; group++)
        {
            for (var index = group; index < RecordCount; index += KeyCount)
            {
                await Assert.That(actual[output]).IsEqualTo(records[index]);
                output++;
            }
        }

        async IAsyncEnumerable<SqlRecord> Pull()
        {
            try
            {
                foreach (var record in records)
                {
                    pulled++;
                    if (disposed == 0 && pulled == CancelAt)
                    {
                        await cancellation.CancelAsync();
                    }

                    yield return record;
                }
            }
            finally
            {
                disposed++;
            }
        }
    }
}

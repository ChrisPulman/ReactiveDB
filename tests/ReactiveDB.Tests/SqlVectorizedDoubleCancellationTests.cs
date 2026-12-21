// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and retry of grouped DOUBLE queries.</summary>
public sealed class SqlVectorizedDoubleCancellationTests
{
    /// <summary>Number of distinct readings.</summary>
    private const int ReadingCount = 2;

    /// <summary>Number of input rows across two scan batches.</summary>
    private const int RecordCount = SqlVectorizedScan.Capacity * 2;

    /// <summary>Rows read in the second batch before cancellation.</summary>
    private const int CancellationOffset = 10;

    /// <summary>Cancellation point after the first batch has been accumulated.</summary>
    private const int CancelAt = SqlVectorizedScan.Capacity + CancellationOffset;

    /// <summary>A canceled DOUBLE-key grouping can be rerun without retaining partial counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DoubleGrouping_RetriesAfterCancellation()
    {
        const string sql = "SELECT d AS x, COUNT(*) AS n FROM t GROUP BY d";
        var rows = await CancelAndRetryAsync(sql);
        await Assert.That(rows.Length).IsEqualTo(ReadingCount);
        await Assert.That(rows[0]["x"]).IsEqualTo((object)1D);
        await Assert.That(rows[1]["x"]).IsEqualTo((object)(double)ReadingCount);
        foreach (var row in rows)
        {
            await Assert.That(row["n"]).IsEqualTo((object)(long)(RecordCount / ReadingCount));
        }
    }

    /// <summary>A canceled distinct DOUBLE aggregate can be rerun without retaining partial distinct state.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctDouble_RetriesAfterCancellation()
    {
        const string sql = "SELECT k AS x, COUNT(DISTINCT d) AS n FROM t GROUP BY k";
        var rows = await CancelAndRetryAsync(sql);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["x"]).IsEqualTo((object)0);
        await Assert.That(rows[0]["n"]).IsEqualTo((object)(long)ReadingCount);
    }

    /// <summary>Cancels deterministically during the second source batch and retries the same records.</summary>
    /// <param name="sql">Grouped query to execute.</param>
    /// <returns>Rows from the successful retry.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>[]> CancelAndRetryAsync(string sql)
    {
        var layout = new SqlLayout("k INTEGER, d DOUBLE");
        var records = new SqlRecord[RecordCount];
        for (var index = 0; index < records.Length; index++)
        {
            records[index] = layout.Build([0, (double)((index % ReadingCount) + 1)], index);
        }

        using var cancellation = new CancellationTokenSource();
        var pulled = 0;
        var disposed = 0;
        SqlVectorization.Enabled = true;
        SqlVectorization.Mode = VectorExecution.Vector;
        var canceled = SqlExtensions.Bind(Pull(), SqlGrammar.Parse(sql), layout.Selectors, cancellation.Token, scan: (layout, false)).Rows;
        await Assert.That(async () => await canceled.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(pulled).IsEqualTo(CancelAt);
        await Assert.That(disposed).IsEqualTo(1);

        var retry = SqlExtensions.Bind(records.ToAsyncEnumerable(), SqlGrammar.Parse(sql), layout.Selectors, CancellationToken.None, scan: (layout, false)).Rows;
        return await retry.ToArrayAsync();

        async IAsyncEnumerable<SqlRecord> Pull()
        {
            try
            {
                foreach (var record in records)
                {
                    pulled++;
                    if (pulled == CancelAt)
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

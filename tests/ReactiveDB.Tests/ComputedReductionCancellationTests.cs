// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and retry of computed aggregate inputs.</summary>
public sealed class ComputedReductionCancellationTests
{
    /// <summary>Enough records to accumulate one batch before cancellation.</summary>
    private const int RecordCount = SqlVectorizedScan.Capacity * 2;

    /// <summary>Cancellation point in the second source batch.</summary>
    private const int CancelAt = SqlVectorizedScan.Capacity + 10;

    /// <summary>Number of distinct source values.</summary>
    private const int ValueCount = 2;

    /// <summary>Rejects cancellation before accessing the calculation batch.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MaterializeDoesNotEvaluateWhenCanceled()
    {
        using var scan = new SqlVectorizedScan([]);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => scan.Materialize(null!, 0, 0, null, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Discards partial aggregate state and allows a clean retry.</summary>
    /// <param name="sql">Computed aggregate query.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT SUM(a + 1) AS n FROM t")]
    [Arguments("SELECT COUNT(DISTINCT a % 2) AS n FROM t")]
    [Arguments("SELECT a % 2 AS k, COUNT(*) AS n FROM t GROUP BY a % 2")]
    public async Task CancellationAllowsRetry(string sql)
    {
        var layout = new SqlLayout("a INTEGER");
        var records = new SqlRecord[RecordCount];
        for (var index = 0; index < records.Length; index++)
        {
            records[index] = layout.Build([index % ValueCount], index);
        }

        using var cancellation = new CancellationTokenSource();
        var pulled = 0;
        var disposed = 0;
        var canceled = SqlExtensions.Bind(Pull(), SqlGrammar.Parse(sql), layout.Selectors, cancellation.Token, scan: (layout, false)).Rows;
        await Assert.That(async () => await canceled.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(pulled).IsEqualTo(CancelAt);
        await Assert.That(disposed).IsEqualTo(1);
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        var plan = sql.Contains("GROUP BY", StringComparison.Ordinal) ? "scan, computed input, grouped aggregate" : "scan, computed input, aggregate";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        var retry = SqlExtensions.Bind(records.ToAsyncEnumerable(), SqlGrammar.Parse(sql), layout.Selectors, CancellationToken.None, scan: (layout, false)).Rows;
        var retried = await retry.ToArrayAsync();
        const long distinctCount = 2;
        if (sql.Contains("GROUP BY", StringComparison.Ordinal))
        {
            await Assert.That(retried.Length).IsEqualTo((int)distinctCount);
            foreach (var row in retried)
            {
                await Assert.That(row["n"]).IsEqualTo((object)(RecordCount / distinctCount));
            }
        }
        else
        {
            await Assert.That(retried.Length).IsEqualTo(1);
            var expected = sql.Contains("DISTINCT", StringComparison.Ordinal) ? (object)distinctCount : (decimal)(RecordCount + (RecordCount / distinctCount));
            await Assert.That(retried[0]["n"]).IsEqualTo(expected);
        }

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

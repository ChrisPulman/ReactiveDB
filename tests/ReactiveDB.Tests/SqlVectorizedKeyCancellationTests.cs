// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that canceled composite grouping can safely retry the same records.</summary>
public sealed class SqlVectorizedKeyCancellationTests
{
    /// <summary>Cancellation point inside the second input batch.</summary>
    private const int CancelAt = 3000;

    /// <summary>Snapshot size.</summary>
    private const int RecordCount = 4096;

    /// <summary>A partially accumulated group state never leaks into a retry.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeGroupingRetriesAfterMidBatchCancellation()
    {
        const string sql = "SELECT k, s, COUNT(*) AS c, SUM(a) AS total FROM t GROUP BY k, s";
        var layout = new SqlLayout("k INTEGER, s VARCHAR, a BIGINT");
        var records = new SqlRecord[RecordCount];
        for (var index = 0; index < records.Length; index++)
        {
            records[index] = layout.Build([1, null, 1L], index);
        }

        using var cancellation = new CancellationTokenSource();
        var pulled = new int[1];
        SqlVectorization.Enabled = true;
        SqlVectorization.Mode = VectorExecution.Vector;
        var canceled = SqlExtensions.Bind(Pull(records, pulled, cancellation), SqlGrammar.Parse(sql), layout.Selectors, cancellation.Token, scan: (layout, false)).Rows;
        await Assert.That(async () => await canceled.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(pulled[0]).IsEqualTo(CancelAt);

        var retry = SqlExtensions.Bind(records.ToAsyncEnumerable(), SqlGrammar.Parse(sql), layout.Selectors, CancellationToken.None, scan: (layout, false)).Rows;
        var result = await retry.ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        await Assert.That(result[0]["k"]).IsEqualTo((object)1);
        await Assert.That(result[0]["s"]).IsNull();
        await Assert.That(result[0]["c"]).IsEqualTo((object)(long)RecordCount);
        await Assert.That(result[0]["total"]).IsEqualTo((object)(decimal)RecordCount);
    }

    /// <summary>Offers a snapshot while synchronously choosing a deterministic cancellation point.</summary>
    /// <param name="records">Snapshot records.</param>
    /// <param name="pulled">Input count.</param>
    /// <param name="cancellation">Statement cancellation source.</param>
    /// <returns>The snapshot stream.</returns>
    private static async IAsyncEnumerable<SqlRecord> Pull(SqlRecord[] records, int[] pulled, CancellationTokenSource cancellation)
    {
        foreach (var record in records)
        {
            pulled[0]++;
            if (pulled[0] == CancelAt)
            {
                await cancellation.CancelAsync();
            }

            yield return record;
        }
    }
}

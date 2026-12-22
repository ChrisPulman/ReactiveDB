// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks execution ownership of computed secondary top N keys.</summary>
public sealed class SqlSecondaryConcurrencyTests
{
    /// <summary>Input spans multiple scan batches.</summary>
    private const int RecordCount = 4099;

    /// <summary>Retained page length.</summary>
    private const int PageSize = 19;

    /// <summary>Skipped ordered rows.</summary>
    private const int Offset = 7;

    /// <summary>Concurrent and repeated readers retain independent computed DOUBLE keys.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SharedBoundPlanRetainsSecondaryKeysAcrossReaders()
    {
        const double reading = 0.5;
        var layout = new SqlLayout("a INTEGER, d DOUBLE");
        var records = new SqlRecord[RecordCount];
        for (var index = 0; index < records.Length; index++)
        {
            records[index] = layout.Build([index, reading], index);
        }

        const string sql = "SELECT a, d, d + a AS secondary FROM t ORDER BY d, d + a DESC LIMIT 19 OFFSET 7";
        var rows = SqlExtensions.Bind(records.ToAsyncEnumerable(), SqlGrammar.Parse(sql), layout.Selectors, CancellationToken.None, scan: (layout, false)).Rows;
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync()
        {
            await start.Task;
            return await rows.ToArrayAsync();
        }

        var first = Task.Run(ReadAsync);
        var second = Task.Run(ReadAsync);
        start.SetResult();
        var retained = await Task.WhenAll(first, second);
        var repeated = await rows.ToArrayAsync();
        foreach (var page in new[] { retained[0], retained[1], repeated })
        {
            await Assert.That(page.Length).IsEqualTo(PageSize);
            for (var position = 0; position < page.Length; position++)
            {
                var expected = RecordCount - 1 - Offset - position;
                await Assert.That(page[position]["a"]).IsEqualTo(expected);
                await Assert.That(page[position]["d"]).IsEqualTo(reading);
                await Assert.That(page[position]["secondary"]).IsEqualTo(expected + reading);
            }
        }

        await Assert.That(ReferenceEquals(retained[0][0], retained[1][0])).IsFalse();
        await Assert.That(ReferenceEquals(retained[0][0], repeated[0])).IsFalse();
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks observer failures and cancellation release rooted Parquet scan handles.</summary>
public sealed class FileParquetPruneObserverTests
{
    /// <summary>Physical identifier column.</summary>
    private const string Id = "id";

    /// <summary>Fixture file name.</summary>
    private const string Filename = "input.parquet";

    /// <summary>Whole-file limit is unused for Parquet streams.</summary>
    private const int WholeFileLimit = 1_024;

    /// <summary>Observers may cancel or throw on read and skip decisions without leaking file handles.</summary>
    /// <param name="cancel">Whether the observer cancels rather than throwing.</param>
    /// <param name="skip">Whether the first group is pruned.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task ObserverStopsScanAndReleasesHandle(bool cancel, bool skip)
    {
        using var root = new TransferRoot();
        var path = root.Combine(Filename);
        await WriteAsync(path);
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        var observedIndex = -1;
        var observedSkip = false;
        var failure = new InvalidOperationException("observer failure");
        var options = new FileQueryOptions(WholeFileLimit)
        {
            ParquetScan = new ParquetScanOptions
            {
                RowGroupVisited = (index, skipped) =>
                {
                    calls++;
                    observedIndex = index;
                    observedSkip = skipped;
                    if (cancel)
                    {
                        cancellation.Cancel();
                        return;
                    }

                    throw failure;
                },
            },
        };
        var value = skip ? 0 : 1;
        var query = root.Database.QueryFilesSqlAsync($"SELECT id FROM read_parquet('input.parquet') WHERE id = {value}", options, cancellation.Token);
        if (cancel)
        {
            await Assert.That(async () => await query.ToArrayAsync()).Throws<OperationCanceledException>();
        }
        else
        {
            var thrown = await Assert.That(async () => await query.ToArrayAsync()).Throws<InvalidOperationException>();
            await Assert.That(thrown).IsSameReferenceAs(failure);
        }

        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(observedIndex).IsEqualTo(0);
        await Assert.That(observedSkip).IsEqualTo(skip);
        await using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanRead).IsTrue();
    }

    /// <summary>Creates two groups so observer cancellation must stop subsequent visits.</summary>
    /// <param name="path">Granted fixture path.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string path)
    {
        await using var stream = File.Create(path);
        var schema = new Dictionary<string, Type> { [Id] = typeof(int) };
        await Parquet.WriteAsync(Rows(), schema, stream, new ParquetWriteOptions { RowGroupSize = 1 }, CancellationToken.None);
    }

    /// <summary>Supplies two physical row groups.</summary>
    /// <returns>Fixture rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        const int second = 2;
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [Id] = 1 };
        yield return new Dictionary<string, object?> { [Id] = second };
    }
}

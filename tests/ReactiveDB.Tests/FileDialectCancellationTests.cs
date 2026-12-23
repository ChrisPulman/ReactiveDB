// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and resource ownership during CSV dialect discovery.</summary>
public sealed class FileDialectCancellationTests
{
    /// <summary>Relative CSV fixture path.</summary>
    private const string FileName = "values.csv";

    /// <summary>Bound used by file query options.</summary>
    private const int WholeFileLimit = 1024;

    /// <summary>Cancels while the direct reader samples beyond the skipped record and header.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DirectDiscoveryCancellationLeavesCallerStreamOpen()
    {
        using var cancellation = new CancellationTokenSource();
        await using var stream = new CancelingStream("ignored\nid\n1\n2\n3\n4\n5\n6\n"u8.ToArray(), cancellation);
        var options = SqlFileOptions.Parse("'input', skip=1, sample_size=-1");
        await Assert.That(async () => await SqlFileCsv.ReadAsync(stream, options, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(stream.ReadCalls).IsEqualTo(CancelingStream.CancelOnRead);
        await Assert.That(stream.Position).IsGreaterThan(0L);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A canceled deferred query releases its file grant before discovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledFileQueryReleasesFile()
    {
        using var root = new TransferRoot();
        var path = root.Combine(FileName);
        await File.WriteAllTextAsync(path, "ignored\nid\n1\n2\n");
        using var cancellation = new CancellationTokenSource();
        const string sql = "SELECT id FROM read_csv('values.csv', skip=1, sample_size=-1)";
        var query = root.Database.QueryFilesSqlAsync(sql, cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.That(async () => await query.ToArrayAsync()).Throws<OperationCanceledException>();
        await using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanRead).IsTrue();
    }

    /// <summary>Cancellation from a rejection callback disposes the active file scan.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectObserverCancellationReleasesFile()
    {
        using var root = new TransferRoot();
        var path = root.Combine(FileName);
        await File.WriteAllTextAsync(path, "ignored\nid\nbad\n1\n");
        using var cancellation = new CancellationTokenSource();
        Task? cancelTask = null;
        string? observedPath = null;
        var calls = 0;
        var options = new FileQueryOptions(WholeFileLimit) { CsvRejected = Reject };
        const string sql = "SELECT id FROM read_csv('values.csv', skip=1, sample_size=-1, header=true, columns={'id':'INTEGER'}, ignore_errors=true)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, options, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(observedPath).IsEqualTo(FileName);
        await Assert.That(cancelTask).IsNotNull();
        await cancelTask!;
        await using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanRead).IsTrue();

        void Reject(string relativePath, CsvReject _)
        {
            observedPath = relativePath;
            calls++;
            cancelTask = cancellation.CancelAsync();
        }
    }

    /// <summary>Limits each read and cancels after discovery has consumed a prefix.</summary>
    /// <param name="data">CSV source bytes.</param>
    /// <param name="cancellation">Source canceled during sampling.</param>
    private sealed class CancelingStream(byte[] data, CancellationTokenSource cancellation) : MemoryStream(data)
    {
        /// <summary>Read on which cancellation is triggered.</summary>
        internal const int CancelOnRead = 5;

        /// <summary>Maximum bytes returned by one read.</summary>
        private const int ReadSize = 4;

        /// <summary>Gets the number of underlying reads.</summary>
        internal int ReadCalls { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ReadCalls++;
            if (ReadCalls == CancelOnRead)
            {
                await cancellation.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return await base.ReadAsync(buffer[..Math.Min(buffer.Length, ReadSize)], cancellationToken);
        }

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}

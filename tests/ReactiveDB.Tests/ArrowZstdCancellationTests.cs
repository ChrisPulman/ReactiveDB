// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks failure boundaries when writing Zstd-compressed Arrow IPC.</summary>
public sealed class ArrowZstdCancellationTests
{
    /// <summary>Number of rows in one writer batch.</summary>
    private const int BatchRows = 4096;

    /// <summary>Width of the padded leading file magic.</summary>
    private const int FileHeaderSize = 8;

    /// <summary>Little-endian IPC continuation and zero-length end marker.</summary>
    private static readonly byte[] EndMarker = [255, 255, 255, 255, 0, 0, 0, 0];

    /// <summary>Gets the single integer column used by the tests.</summary>
    private static Dictionary<string, Type> Schema => new() { ["value"] = typeof(int) };

    /// <summary>Cancellation after a full batch leaves that batch intact without writing closing structures.</summary>
    /// <param name="file">Whether to write a file.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationAfterBatchLeavesOutputOpenWithoutTrailer(bool file)
    {
        using var cancellation = new CancellationTokenSource();
        await using var output = new MemoryStream();
        await Assert.That(async () => await WriteAsync(CancelAfterBatch(cancellation), output, file, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(output.CanWrite).IsTrue();

        var partial = output.ToArray();
        await using var complete = new MemoryStream();
        await Assert.That(await WriteAsync(Rows(), complete, file, CancellationToken.None)).IsEqualTo((long)BatchRows);
        var full = complete.ToArray();
        await Assert.That(partial.Length < full.Length).IsTrue();
        await Assert.That(full.AsSpan(0, partial.Length).SequenceEqual(partial)).IsTrue();
        if (file)
        {
            await Assert.That(full.AsSpan().EndsWith("ARROW1"u8)).IsTrue();
        }
        else
        {
            await Assert.That(full.AsSpan(partial.Length).SequenceEqual(EndMarker)).IsTrue();
        }

        // Append a stream end marker to verify that the partial output contains a complete batch.
        await using var readable = new MemoryStream([.. partial.AsSpan(file ? FileHeaderSize : 0).ToArray(), .. EndMarker]);
        var rows = await ArrowIpc.ReadStreamAsync(readable, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(BatchRows);
    }

    /// <summary>Propagates the original destination error and leaves the destination open.</summary>
    /// <param name="file">Whether to write a file.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DestinationWriteErrorPropagates(bool file)
    {
        const int filePrefixWrites = 2;
        var expected = new IOException("destination failure");
        await using var output = new FailingStream(file ? filePrefixWrites : 1, expected);
        var actual = await Assert.That(async () => await WriteAsync(Rows(), output, file, CancellationToken.None)).Throws<IOException>();
        await Assert.That(actual).IsSameReferenceAs(expected);
        await Assert.That(output.CanWrite).IsTrue();
    }

    /// <summary>Writes rows using the requested compressed IPC format.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="output">Destination stream.</param>
    /// <param name="file">Whether to write a file.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    private static ValueTask<long> WriteAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows, Stream output, bool file, CancellationToken token) =>
        file ? ArrowIpc.WriteZstdFileAsync(rows, Schema, output, token) : ArrowIpc.WriteZstdStreamAsync(rows, Schema, output, token);

    /// <summary>Creates exactly one batch of rows.</summary>
    /// <returns>The rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows() =>
        Enumerable.Repeat<IReadOnlyDictionary<string, object?>>(new Dictionary<string, object?> { ["value"] = 1 }, BatchRows).ToAsyncEnumerable();

    /// <summary>Yields a full batch before canceling the writer during enumeration.</summary>
    /// <param name="cancellation">Source shared with the writer.</param>
    /// <returns>The rows before cancellation.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> CancelAfterBatch(CancellationTokenSource cancellation)
    {
        await foreach (var row in Rows())
        {
            yield return row;
        }

        await cancellation.CancelAsync();
        cancellation.Token.ThrowIfCancellationRequested();
    }

    /// <summary>A writable destination that fails after a specified number of successful writes.</summary>
    /// <param name="successfulWrites">Number of writes allowed before the failure.</param>
    /// <param name="failure">Exception to propagate.</param>
    private sealed class FailingStream(int successfulWrites, IOException failure) : MemoryStream
    {
        /// <summary>Number of writes observed.</summary>
        private int _writes;

        /// <summary>Writes until the configured failure point.</summary>
        /// <param name="buffer">Bytes to write.</param>
        /// <param name="cancellationToken">Cancellation signal.</param>
        /// <returns>Write completion.</returns>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_writes == successfulWrites)
            {
                return ValueTask.FromException(failure);
            }

            _writes++;
            return base.WriteAsync(buffer, cancellationToken);
        }
    }
}

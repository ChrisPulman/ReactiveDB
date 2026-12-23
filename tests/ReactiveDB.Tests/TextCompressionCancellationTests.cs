// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation while Zstandard text readers await compressed source bytes.</summary>
public sealed class TextCompressionCancellationTests
{
    /// <summary>The decoded input byte ceiling.</summary>
    private const int Ceiling = 1024;

    /// <summary>The bounded diagnostic timeout for the deterministic source gate.</summary>
    private static readonly TimeSpan GateTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Both statement and consumer cancellation interrupt pending compressed reads without closing the source.</summary>
    /// <param name="json">Whether to query JSON instead of CSV.</param>
    /// <param name="consumerCancellation">Whether to cancel the enumeration token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task PendingSourceReadCancellation(bool json, bool consumerCancellation)
    {
        using var compressor = new ZstdSharp.Compressor();
        var plain = json ? "[{\"name\":\"Ada\"}]"u8.ToArray() : "name\nAda\n"u8.ToArray();
        await using var source = new GatedSource(compressor.Wrap(plain).ToArray());
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var query = json
            ? source.QueryJsonAutoAsync(QueryCompression.Zstandard, Ceiling, 1, Ceiling, "SELECT name FROM read_json_auto('input')", statement.Token)
            : source.QueryCsvAutoAsync(QueryCompression.Zstandard, Ceiling, "SELECT name FROM read_csv_auto('input')", statement.Token);
        await using (var cursor = query.GetAsyncEnumerator(consumer.Token))
        {
            var pending = cursor.MoveNextAsync().AsTask();
            await source.Waiting.Task.WaitAsync(GateTimeout);
            await (consumerCancellation ? consumer : statement).CancelAsync();
            await Assert.That(async () => await pending.WaitAsync(GateTimeout)).Throws<OperationCanceledException>();
        }

        await Assert.That(source.CanRead).IsTrue();
        await Assert.That(source.Position).IsEqualTo(0L);
    }

    /// <summary>Signals a compressed read and waits for cancellation before delivering any source bytes.</summary>
    /// <param name="bytes">Valid compressed fixture.</param>
    private sealed class GatedSource(byte[] bytes) : MemoryStream(bytes, false)
    {
        /// <summary>Gets the signal that an asynchronous compressed read has started.</summary>
        internal TaskCompletionSource<bool> Waiting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            _ = buffer;
            _ = Waiting.TrySetResult(true);
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }
}

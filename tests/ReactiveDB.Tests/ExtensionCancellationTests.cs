// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Active cancellation for asynchronous extension operators and interchange queries without prior mid-stream coverage (R10).</summary>
public sealed class ExtensionCancellationTests
{
    /// <summary>Items available from each source.</summary>
    private const int SourceItems = 64;

    /// <summary>Item at which the source requests cancellation.</summary>
    private const int CancelAt = 5;

    /// <summary>Partition modulus used by grouping operators.</summary>
    private const int Partitions = 3;

    /// <summary>Records per generated text input.</summary>
    private const int TextRecords = 4096;

    /// <summary>Number of operator scenarios.</summary>
    private const int Operators = 14;

    /// <summary>Second bucket count and ingestion chunk size.</summary>
    private const int Pair = 2;

    /// <summary>Median quantile.</summary>
    private const decimal Median = 0.5M;

    /// <summary>Grouping sets for a partition and a grand total.</summary>
    private static readonly Func<int, int>?[] Sets = [static x => x % Partitions, null];

    /// <summary>Operator scenarios; each consumes a source that requests cancellation without observing it.</summary>
    private static readonly Func<IAsyncEnumerable<int>, CancellationToken, Task>[] Scenarios =
    [
        static (source, token) => Drain(source.AggregateBy(static x => x % Partitions, static _ => 0, static (sum, x) => sum + x, null, token)),
        static (source, token) => Drain(source.ScanBy(static x => x % Partitions, static _ => 0, static (sum, x) => sum + x, static (_, sum) => sum, null, token)),
        static (source, token) => Drain(source.AggregateBySets(Sets, static () => 0, static (sum, x) => sum + x, null, token)),
        static (source, token) => Drain(source.InnerHashJoin(Clean(), static x => x, static y => y, static (x, _) => x, null, token)),
        static (source, token) => Drain(source.OuterHashJoin(Clean(), static x => x, static y => y, (static (x, _) => x, static x => x, static y => y), null, token)),
        static (source, token) => Drain(source.SemiJoin(Clean(), static x => x, static y => y, null, token)),
        static (source, token) => Drain(source.AntiJoin(Clean(), static x => x, static y => y, null, token)),
        static (source, token) => Drain(source.LateralJoin(static (x, _) => Single(x), static (_, _) => true, (static (x, _) => x, null), token)),
        static (source, token) => Drain(source.Pivot(static x => x % Partitions, static x => x % Pair, static () => 0, static (count, _) => count + 1, token)),
        static (source, token) => Drain(source.Unnest(static x => new[] { x, x }, token)),
        static async (source, token) => _ = await source.ReservoirQuantileAsync(Median, SourceItems, token),
        static async (source, token) => _ = await new Table<int, int>(static x => x).InsertFromAsync(source, token),
        static (source, token) => Drain(new Table<int, int>(static x => x).IngestAsync(source, Pair, static x => x, token)),
        static (source, token) => Drain(Batches(source).WhereBetween(0, SourceItems, token)),
    ];

    /// <summary>Every operator stops pulling input once cancellation is requested mid-stream.</summary>
    /// <param name="scenario">Index into <see cref="Scenarios"/>.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task OperatorStopsAfterCancellation([MatrixRange<int>(0, Operators - 1)] int scenario)
    {
        using var cancellation = new CancellationTokenSource();
        var produced = new StrongBox<int>();
        await Assert.That(async () => await Scenarios[scenario](Cancelling(cancellation, produced), cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(produced.Value).IsEqualTo(CancelAt);
    }

    /// <summary>CSV, JSON and blob queries observe cancellation requested after their first input read.</summary>
    /// <param name="format">Input format.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("csv")]
    [Arguments("json")]
    [Arguments("blob")]
    public async Task InterchangeQueryObservesCancellationDuringInput(string format)
    {
        using var cancellation = new CancellationTokenSource();
        var text = new StringBuilder(format == "csv" ? "id\n" : string.Empty);
        for (var id = 0; id < TextRecords; id++)
        {
            _ = text.Append(format == "csv" ? $"{id}\n" : $"{{\"id\":{id}}}\n");
        }

        await using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(text.ToString()));
        await using var input = new CancelAfterFirstRead(bytes, cancellation);
        var rows = format switch
        {
            "csv" => new StreamReader(input).QueryCsvAutoAsync("SELECT count(*) AS n FROM read_csv_auto('input')", cancellation.Token),
            "json" => input.QueryJsonObjectsAsync(TextRecords, "SELECT count(*) AS n FROM read_json_objects('input')", cancellation.Token),
            _ => input.QueryBlobReadAsync("SELECT size FROM read_blob('input')", "data", null, TextRecords * TextRecords, cancellation.Token),
        };
        await Assert.That(async () => await rows.ToArrayAsync(CancellationToken.None)).Throws<OperationCanceledException>();
        await Assert.That(input.Reads).IsGreaterThanOrEqualTo(1);
        await Assert.That(input.Position).IsLessThan(bytes.Length);
    }

    /// <summary>Consumes an operator's output.</summary>
    /// <typeparam name="T">Output type.</typeparam>
    /// <param name="rows">Output.</param>
    /// <returns>Completion.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task<T[]> Drain<T>(IAsyncEnumerable<T> rows) => rows.ToArrayAsync(CancellationToken.None).AsTask();

    /// <summary>Yields items and requests cancellation at <see cref="CancelAt"/> without observing any token.</summary>
    /// <param name="cancellation">Cancellation source.</param>
    /// <param name="produced">Items produced.</param>
    /// <returns>Items.</returns>
    private static async IAsyncEnumerable<int> Cancelling(CancellationTokenSource cancellation, StrongBox<int> produced)
    {
        for (var item = 0; item < SourceItems; item++)
        {
            await Task.CompletedTask;
            produced.Value++;
            if (produced.Value == CancelAt)
            {
                await cancellation.CancelAsync();
            }

            yield return item;
        }
    }

    /// <summary>Yields a clean right-hand input.</summary>
    /// <returns>Items.</returns>
    private static async IAsyncEnumerable<int> Clean()
    {
        for (var item = 0; item < SourceItems; item++)
        {
            await Task.CompletedTask;
            yield return item;
        }
    }

    /// <summary>Yields one lateral match.</summary>
    /// <param name="value">Value.</param>
    /// <returns>One item.</returns>
    private static async IAsyncEnumerable<int> Single(int value)
    {
        await Task.CompletedTask;
        yield return value;
    }

    /// <summary>Wraps each item in a single-value batch.</summary>
    /// <param name="source">Items.</param>
    /// <returns>Batches.</returns>
    private static async IAsyncEnumerable<ReadOnlyMemory<int>> Batches(IAsyncEnumerable<int> source)
    {
        await foreach (var item in source)
        {
            yield return new[] { item };
        }
    }

    /// <summary>Delegates reads and requests cancellation once the first read completes.</summary>
    /// <param name="inner">Source bytes.</param>
    /// <param name="cancellation">Cancellation source.</param>
    private sealed class CancelAfterFirstRead(Stream inner, CancellationTokenSource cancellation) : Stream
    {
        /// <summary>Largest chunk returned per read so the input spans many reads.</summary>
        private const int Chunk = 16;

        /// <inheritdoc/>
        public override bool CanRead => true;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => false;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position
        {
            get => inner.Position;
            set => throw new NotSupportedException();
        }

        /// <summary>Gets the number of asynchronous reads requested.</summary>
        internal int Reads { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Reads++;
            var count = await inner.ReadAsync(buffer[..Math.Min(buffer.Length, Chunk)], CancellationToken.None);
            await cancellation.CancelAsync();
            return count;
        }

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Flush()
        {
        }

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Writes ORC files to caller-owned streams.</summary>
public static partial class OrcFile
{
    /// <summary>Default number of input rows per stripe.</summary>
    private const int DefaultStripeRows = 256;

    /// <summary>Writes an uncompressed ORC container with direct scalar columns.</summary>
    /// <param name="destination">Writable output at the beginning of a new file, left open.</param>
    /// <param name="columns">Ordered fields.</param>
    /// <param name="rows">Rows in schema order.</param>
    /// <returns>Completion after the trailing postscript.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream destination, IReadOnlyList<OrcColumn> columns, IAsyncEnumerable<object?[]> rows) =>
        WriteAsync(destination, columns, rows, CancellationToken.None);

    /// <summary>Writes an uncompressed ORC container with at most 256 rows per stripe.</summary>
    /// <param name="destination">Writable output at the beginning of a new file, left open.</param>
    /// <param name="columns">Ordered fields.</param>
    /// <param name="rows">Rows in schema order.</param>
    /// <param name="cancellationToken">Cancels enumeration and output.</param>
    /// <returns>Completion after the trailing postscript.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream destination, IReadOnlyList<OrcColumn> columns, IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken) =>
        WriteAsync(destination, columns, rows, DefaultStripeRows, cancellationToken);

    /// <summary>Writes bounded stripes without seeking or retaining caller row buffers.</summary>
    /// <param name="destination">Writable output at the beginning of a new file, left open.</param>
    /// <param name="columns">Ordered fields, captured before writing.</param>
    /// <param name="rows">Rows in schema order.</param>
    /// <param name="stripeRows">Maximum rows per stripe, between one and one million.</param>
    /// <param name="cancellationToken">Cancels enumeration and output.</param>
    /// <returns>Completion after the trailing postscript.</returns>
    /// <exception cref="ArgumentException">A stream, schema or stripe setting is invalid.</exception>
    /// <exception cref="InvalidDataException">A row cannot be encoded or a stripe exceeds its budget.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteAsync(Stream destination, IReadOnlyList<OrcColumn> columns, IAsyncEnumerable<object?[]> rows, int stripeRows, CancellationToken cancellationToken) =>
        WriteAsync(destination, columns, rows, new OrcWriteOptions { StripeRows = stripeRows }, cancellationToken);

    /// <summary>Writes scalar stripes with optional independent block compression.</summary>
    /// <param name="destination">Caller-owned output.</param>
    /// <param name="columns">Ordered schema.</param>
    /// <param name="rows">Input records.</param>
    /// <param name="options">Stripe and compression settings.</param>
    /// <param name="cancellationToken">Cancels input, compression and output.</param>
    /// <returns>Completion after the postscript.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Unsupported codec or size.</exception>
    /// <exception cref="ArgumentException">Invalid destination or encoding settings.</exception>
    public static Task WriteAsync(Stream destination, IReadOnlyList<OrcColumn> columns, IAsyncEnumerable<object?[]> rows, OrcWriteOptions options, CancellationToken cancellationToken)
    {
        const int minimumBlock = 1024;
        const int maximumBlock = 4_194_304;
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.BlockSize, minimumBlock);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.BlockSize, maximumBlock);
        if (!Enum.IsDefined(options.Compression))
        {
            throw new ArgumentOutOfRangeException(nameof(options));
        }

        var stripeRows = options.StripeRows;
        const int cellLimit = 16 * MaxValues;
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stripeRows);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stripeRows, MaxValues);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The ORC destination must be writable.", nameof(destination));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var schema = ExportSchema(columns);
        return ExportAsync(destination, schema, rows, options, Math.Min(stripeRows, cellLimit / schema.Length), cancellationToken);
    }

    /// <summary>Validates field declarations before emitting the magic header.</summary>
    /// <param name="columns">Requested schema.</param>
    /// <returns>Immutable column descriptors in original order.</returns>
    /// <exception cref="ArgumentException">Column names or types are invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is unsupported.</exception>
    private static OrcColumn[] ExportSchema(IReadOnlyList<OrcColumn> columns)
    {
        const int maximumColumns = 1024;
        const int maximumNameBytes = 4096;
        const int maximumPrecision = 38;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns.Count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns.Count, maximumColumns);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var result = new OrcColumn[columns.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var field = columns[i];
            ArgumentNullException.ThrowIfNull(field);
            ArgumentException.ThrowIfNullOrWhiteSpace(field.Name);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(OrcWriteBudget.Utf8.GetByteCount(field.Name), maximumNameBytes);
            if (field.Name.Contains('\0') || !names.Add(field.Name))
            {
                throw new ArgumentException("Invalid or duplicate ORC field name.", nameof(columns));
            }

            if (!Enum.IsDefined(field.Kind))
            {
                throw new ArgumentOutOfRangeException(nameof(columns));
            }

            if (field.Kind == OrcColumnKind.Decimal)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(field.Precision);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(field.Precision, maximumPrecision);
                ArgumentOutOfRangeException.ThrowIfNegative(field.Scale);
                ArgumentOutOfRangeException.ThrowIfGreaterThan(field.Scale, field.Precision);
            }

            result[i] = field;
        }

        return result;
    }

    /// <summary>Streams stripes sequentially, followed by the directory and postscript.</summary>
    /// <param name="destination">Output stream.</param>
    /// <param name="schema">Captured fields.</param>
    /// <param name="rows">Input records.</param>
    /// <param name="options">Block encoding.</param>
    /// <param name="stripeRows">Effective row limit.</param>
    /// <param name="token">Write cancellation.</param>
    /// <returns>File completion.</returns>
    private static async Task ExportAsync(Stream destination, OrcColumn[] schema, IAsyncEnumerable<object?[]> rows, OrcWriteOptions options, int stripeRows, CancellationToken token)
    {
        using var blocks = new OrcBlockWriter(options);
        var stripe = new OutputStripe(schema);
        var entries = new List<OrcStripe>();
        ulong total = 0;
        await destination.WriteAsync("ORC"u8.ToArray(), token).ConfigureAwait(false);
        await using var cursor = rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            stripe.Add(cursor.Current);
            total++;
            if (stripe.Count == stripeRows)
            {
                await stripe.WriteAsync(destination, blocks, entries, token).ConfigureAwait(false);
            }
        }

        token.ThrowIfCancellationRequested();
        if (stripe.Count > 0)
        {
            await stripe.WriteAsync(destination, blocks, entries, token).ConfigureAwait(false);
        }

        var footer = OrcFooterWriter.Footer(schema, entries, stripe.Offset - ThirdField, total);
        var length = await blocks.WriteAsync(destination, footer, token).ConfigureAwait(false);
        await destination.WriteAsync(OrcFooterWriter.Postscript(length, options.Compression, options.BlockSize), token).ConfigureAwait(false);
    }

    /// <summary>Holds one stripe while its rows are converted to column streams.</summary>
    private sealed class OutputStripe
    {
        /// <summary>Stream byte guard.</summary>
        private readonly OrcWriteBudget _budget = new();

        /// <summary>Ordered field encoders.</summary>
        private readonly OrcWriterColumn[] _writers;

        /// <summary>Reused stripe footer.</summary>
        private readonly ArrayBufferWriter<byte> _footer = new();

        /// <summary>Ordered payload ranges for the current stripe.</summary>
        private readonly List<(int Column, int Kind, ReadOnlyMemory<byte> Data)> _streams = [];

        /// <summary>Initializes a new instance of the <see cref="OutputStripe"/> class.</summary>
        /// <param name="schema">Captured fields.</param>
        internal OutputStripe(OrcColumn[] schema)
        {
            _writers = new OrcWriterColumn[schema.Length];
            for (var i = 0; i < schema.Length; i++)
            {
                _writers[i] = new(schema[i], _budget);
            }
        }

        /// <summary>Gets the next physical stripe position.</summary>
        internal ulong Offset { get; private set; } = ThirdField;

        /// <summary>Gets the pending row count.</summary>
        internal int Count { get; private set; }

        /// <summary>Encodes a complete input record.</summary>
        /// <param name="row">Current values.</param>
        /// <exception cref="InvalidDataException">The row does not match the schema.</exception>
        internal void Add(object?[] row)
        {
            if (row is null || row.Length != _writers.Length)
            {
                throw new InvalidDataException("ORC row width does not match the schema.");
            }

            for (var i = 0; i < row.Length; i++)
            {
                _writers[i].Add(row[i]);
            }

            Count++;
        }

        /// <summary>Writes one stripe and records its exact byte ranges.</summary>
        /// <param name="destination">Open output.</param>
        /// <param name="blocks">Physical stream writer.</param>
        /// <param name="entries">File directory.</param>
        /// <param name="token">Write cancellation.</param>
        /// <returns>Completion after the stripe footer.</returns>
        internal async ValueTask WriteAsync(Stream destination, OrcBlockWriter blocks, List<OrcStripe> entries, CancellationToken token)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(entries.Count, MaxValues);
            for (var i = 0; i < _writers.Length; i++)
            {
                _writers[i].Finish(i + 1, _streams);
            }

            var start = Offset;
            foreach (var stream in _streams)
            {
                var length = await blocks.WriteAsync(destination, stream.Data, token).ConfigureAwait(false);
                OrcStripeWriter.Stream(_footer, stream.Column, stream.Kind, length);
                Offset += (ulong)length;
            }

            OrcStripeWriter.Complete(_footer, _writers.Length);
            _budget.Consume(_footer.WrittenCount);
            var size = (ulong)await blocks.WriteAsync(destination, _footer.WrittenMemory, token).ConfigureAwait(false);
            entries.Add(new(start, 0, Offset - start, size, (ulong)Count));
            Offset += size;
            _streams.Clear();
            _footer.ResetWrittenCount();
            foreach (var writer in _writers)
            {
                writer.Reset();
            }

            Count = 0;
            _budget.Reset();
            blocks.Reset();
        }
    }
}

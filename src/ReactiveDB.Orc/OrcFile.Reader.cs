// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams ORC rows from a seekable file.</summary>
public static partial class OrcFile
{
    /// <summary>Maximum size of any one encoded stripe or decoded stream.</summary>
    internal const int MaxStreamBytes = 64 * 1024 * 1024;

    /// <summary>Maximum entries per column per stripe.</summary>
    internal const int MaxValues = 1_000_000;

    /// <summary>Reads rows from a caller-owned seekable stream starting at file offset zero.</summary>
    /// <param name="source">ORC input, left open.</param>
    /// <returns>Rows in file order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(Stream source) =>
        ReadAsync(source, CancellationToken.None);

    /// <summary>Reads rows asynchronously, buffering one bounded stripe at a time.</summary>
    /// <param name="source">Seekable ORC input, left open.</param>
    /// <param name="cancellationToken">Cancels reads and column decoding.</param>
    /// <returns>Rows in file order.</returns>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="NotSupportedException">The input is not seekable or uses an unsupported feature.</exception>
    /// <exception cref="FormatException">Malformed ORC framing, schema or column.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        Stream source,
        CancellationToken cancellationToken) =>
        ReadAsync(source, MaxStreamBytes, cancellationToken);

    /// <summary>Reads records with an explicit limit on the combined column bytes in each stripe.</summary>
    /// <param name="source">Caller-owned seekable ORC file.</param>
    /// <param name="maximumDecodedStripeBytes">Maximum expanded column stream bytes per stripe, from 1 through 64 MiB.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Records in file order.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        Stream source,
        int maximumDecodedStripeBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumDecodedStripeBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumDecodedStripeBytes, MaxStreamBytes);
        return ReadRowsAsync(ReadBatchesCoreAsync(source, maximumDecodedStripeBytes, default, 0, ulong.MaxValue, CancellationToken.None), cancellationToken);
    }

    /// <summary>Materializes rows on demand from the same columnar scan.</summary>
    /// <param name="batches">Decoded stripes.</param>
    /// <param name="token">Combined cancellation signal.</param>
    /// <returns>Projected dictionaries.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRowsAsync(
        IAsyncEnumerable<OrcBatch> batches,
        [EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var batch in batches.WithCancellation(token).ConfigureAwait(false))
        {
            for (var index = 0; index < batch.RowCount; index++)
            {
                token.ThrowIfCancellationRequested();
                yield return batch.Row(index);
            }
        }
    }

    /// <summary>Enumerates bounded stripe batches.</summary>
    /// <param name="source">Container stream.</param>
    /// <param name="budget">Decoded column byte limit per stripe.</param>
    /// <param name="projection">Requested root fields or nested paths.</param>
    /// <param name="skip">Rows before the requested range.</param>
    /// <param name="remaining">Maximum rows to emit.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Rows.</returns>
    /// <exception cref="NotSupportedException">Non-seekable stream.</exception>
    /// <exception cref="FormatException">Oversized stripe.</exception>
    private static async IAsyncEnumerable<OrcBatch> ReadBatchesCoreAsync(
        Stream source,
        int budget,
        (string[]? Names, OrcFieldSelection? Fields) projection,
        ulong skip,
        ulong remaining,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!source.CanSeek)
        {
            throw new NotSupportedException("ORC input must be seekable.");
        }

        var (metadata, compression) = await DirectoryAsync(source, cancellationToken).ConfigureAwait(false);
        var (root, included, layout) = BindProjection(metadata.Types, projection, cancellationToken);
        var fieldNames = Array.AsReadOnly([.. root.FieldNames]);
        var offset = skip;
        foreach (var stripe in metadata.Stripes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (remaining == 0)
            {
                yield break;
            }

            if (skip != 0 && skip >= stripe.RowCount)
            {
                skip -= stripe.RowCount;
                continue;
            }

            var size = stripe.IndexLength + stripe.DataLength + stripe.FooterLength;
            if (size > MaxStreamBytes || stripe.RowCount > MaxValues)
            {
                throw new FormatException("ORC stripe exceeds the configured decoding limits.");
            }

            var columns = await ReadStripeAsync(source, stripe, metadata.Types.Count, included, (compression, budget), cancellationToken).ConfigureAwait(false);
            var decoder = new StripeDecoder(layout, columns, cancellationToken);
            var fields = decoder.Fields(root, (int)stripe.RowCount, 0);
            var take = Math.Min(stripe.RowCount - skip, remaining);
            if (take == 0)
            {
                continue;
            }

            var start = (int)skip;
            remaining -= take;
            skip = 0;
            yield return new(fieldNames, fields, start, (int)take, offset);
            offset += take;
        }
    }

    /// <summary>Loads the postscript and footer without reading column payloads.</summary>
    /// <param name="source">Seekable file.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Metadata and compression block size.</returns>
    /// <exception cref="FormatException">Invalid ORC framing.</exception>
    private static async ValueTask<(OrcMetadata Metadata, Compression Compression)> DirectoryAsync(Stream source, CancellationToken token)
    {
        var length = source.Length;
        if (length < FourthField || !(await RangeAsync(source, 0, ThirdField, token).ConfigureAwait(false)).AsSpan().SequenceEqual("ORC"u8))
        {
            throw new FormatException("Invalid ORC file header.");
        }

        var last = await RangeAsync(source, length - 1, 1, token).ConfigureAwait(false);
        var start = length - 1 - last[0];
        if (last[0] == 0 || start < ThirdField)
        {
            throw new FormatException("Invalid ORC postscript length.");
        }

        var post = await RangeAsync(source, start, last[0], token).ConfigureAwait(false);
        var tail = Tail(post, start);
        var footer = await RangeAsync(source, start - tail.Size, tail.Size, token).ConfigureAwait(false);
        return (Footer(footer, tail.End, tail.Compression, token), tail.Compression);
    }

    /// <summary>Reads exactly one validated file range.</summary>
    /// <param name="source">Caller stream.</param>
    /// <param name="offset">Absolute byte offset.</param>
    /// <param name="size">Number of bytes.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Owned bytes.</returns>
    private static async ValueTask<byte[]> RangeAsync(Stream source, long offset, int size, CancellationToken token)
    {
        source.Position = offset;
        var result = GC.AllocateUninitializedArray<byte>(size);
        await source.ReadExactlyAsync(result, token).ConfigureAwait(false);
        return result;
    }

    /// <summary>Returns the original data slice or its decoded bytes.</summary>
    /// <param name="input">Encoded payload.</param>
    /// <param name="compression">Codec and block size.</param>
    /// <param name="remaining">Available output bytes.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Readable payload.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReadOnlyMemory<byte> Expand(ReadOnlyMemory<byte> input, Compression compression, int remaining, CancellationToken token) =>
        compression.Size == 0 ? input : InflateOrc(input.Span, compression, remaining, token);

    /// <summary>Stripe-local stream slices and encoding metadata for a column.</summary>
    private sealed class ColumnStreams
    {
        /// <summary>Gets the time zone declared by the writer for this stripe.</summary>
        internal string? WriterTimeZone { get; init; }

        /// <summary>Gets the encoding identifier.</summary>
        internal int Encoding { get; init; }

        /// <summary>Gets the number of dictionary entries.</summary>
        internal int DictionarySize { get; init; }

        /// <summary>Gets a value indicating whether integer streams use RLEv2.</summary>
        internal bool V2 => Encoding >= SecondField;

        /// <summary>Gets a value indicating whether the column uses a dictionary.</summary>
        internal bool DictionaryEncoded => (Encoding & 1) != 0;

        /// <summary>Gets decoded streams by kind.</summary>
        internal Dictionary<int, ReadOnlyMemory<byte>> Streams { get; } = [];

        /// <summary>Gets a stream or an empty slice for omitted data.</summary>
        /// <param name="kind">Stream kind.</param>
        /// <returns>Column bytes.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ReadOnlySpan<byte> Get(int kind) => Streams.GetValueOrDefault(kind).Span;
    }
}

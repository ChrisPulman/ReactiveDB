// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.IO.Compression;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Queries explicitly compressed inputs within a decoded byte budget.</summary>
public static class CompressedQueryExtensions
{
    /// <summary>Compressed caller-owned stream operations.</summary>
    /// <param name="stream">Compressed source, left open.</param>
    extension(Stream stream)
    {
        /// <summary>Decodes bounded JSON input and delegates schema discovery to the JSON reader.</summary>
        /// <param name="compression">Explicit compression format.</param>
        /// <param name="maxDecodedBytes">Positive maximum decoded bytes consumed during enumeration.</param>
        /// <param name="sampleSize">Positive schema sample size.</param>
        /// <param name="maxObjectBytes">Positive per-object byte limit.</param>
        /// <param name="sql">Query containing a JSON reader over input.</param>
        /// <param name="cancellationToken">Cancellation signal.</param>
        /// <returns>Projected rows.</returns>
        public async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryJsonAutoAsync(
            QueryCompression compression,
            int maxDecodedBytes,
            int sampleSize,
            int maxObjectBytes,
            string sql,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await using var decoded = Decode(stream, compression, maxDecodedBytes, sql, cancellationToken);
            await foreach (var row in decoded.QueryJsonAutoAsync(sampleSize, maxObjectBytes, sql, cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }
        }

        /// <summary>Decodes bounded UTF-8 CSV input and delegates dialect and schema discovery.</summary>
        /// <param name="compression">Explicit compression format.</param>
        /// <param name="maxDecodedBytes">Positive maximum decoded bytes consumed during enumeration.</param>
        /// <param name="sql">Query containing read_csv_auto over input.</param>
        /// <param name="cancellationToken">Cancellation signal.</param>
        /// <returns>Projected rows.</returns>
        public async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryCsvAutoAsync(
            QueryCompression compression,
            int maxDecodedBytes,
            string sql,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await using var decoded = Decode(stream, compression, maxDecodedBytes, sql, cancellationToken);
            using var reader = new Utf8TextReader(decoded, true);
            await foreach (var row in reader.QueryCsvAutoAsync(sql, cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }
        }
    }

    /// <summary>Creates a streaming decoder that leaves its source open.</summary>
    /// <param name="stream">Compressed source.</param>
    /// <param name="compression">Explicit framing.</param>
    /// <param name="maximum">Decoded byte ceiling.</param>
    /// <param name="sql">Query text.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Owned decoder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Unknown compression format.</exception>
    private static BoundedDecodedStream Decode(Stream stream, QueryCompression compression, int maximum, string sql, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximum);
        token.ThrowIfCancellationRequested();
        var decoder = compression switch
        {
            QueryCompression.GZip => new GZipStream(new GzipFrameSource(stream), CompressionMode.Decompress),
            QueryCompression.Brotli => new BrotliStream(stream, CompressionMode.Decompress, leaveOpen: true),
            QueryCompression.ZLib => new ZLibStream(stream, CompressionMode.Decompress, leaveOpen: true),
            QueryCompression.Zstandard => TextCodec.ZstandardDecoder(stream),
            _ => throw new ArgumentOutOfRangeException(nameof(compression)),
        };
        return new(decoder, maximum);
    }
}

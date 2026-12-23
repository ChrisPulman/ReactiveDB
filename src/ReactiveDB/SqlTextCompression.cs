// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB;

/// <summary>Resolves outer text compression separately for each source or destination.</summary>
internal static class SqlTextCompression
{
    /// <summary>Resolves named COPY and table function codecs.</summary>
    /// <param name="name">Optional codec name.</param>
    /// <returns>Explicit codec, or null for suffix inference.</returns>
    /// <exception cref="FormatException">Unsupported text compression.</exception>
    internal static ParquetCompression? Parse(string? name) =>
        name?.ToUpperInvariant() switch
        {
            null or "AUTO" => null,
            "GZIP" => ParquetCompression.Gzip,
            "ZSTD" or "ZSTANDARD" => ParquetCompression.Zstandard,
            "NONE" or "UNCOMPRESSED" => ParquetCompression.Uncompressed,
            _ => throw new FormatException("Unsupported text COMPRESSION. Supported codecs: auto, none, gzip, zstd."),
        };

    /// <summary>Removes a recognized transport suffix before inferring the data format.</summary>
    /// <param name="path">Original path.</param>
    /// <returns>File name including its data extension.</returns>
    internal static string StripSuffix(string path) =>
        Suffix(path) == ParquetCompression.Uncompressed ? path : path[..^Path.GetExtension(path).Length];

    /// <summary>Creates a bounded reader over one compressed file.</summary>
    /// <param name="file">Owned by the calling transfer.</param>
    /// <param name="path">Expanded file name.</param>
    /// <param name="codec">Explicit compression choice.</param>
    /// <param name="maximum">Maximum decoded input size.</param>
    /// <returns>Optional decoder leaving the underlying file open.</returns>
    /// <exception cref="InvalidDataException">No compressed frame is present.</exception>
    internal static Stream? Decode(FileStream file, string path, ParquetCompression? codec, long maximum)
    {
        codec ??= Suffix(path);
        if (codec == ParquetCompression.Uncompressed)
        {
            return null;
        }

        if (file.Length == 0)
        {
            throw new InvalidDataException("Missing compressed data frame.");
        }

        var decoder = codec == ParquetCompression.Gzip
            ? new GZipStream(new GzipFrameSource(file), CompressionMode.Decompress)
            : TextCodec.ZstandardDecoder(file);
        return new BoundedDecodedStream(decoder, maximum);
    }

    /// <summary>Creates a streaming encoder selected by destination rather than staging suffix.</summary>
    /// <param name="file">Staged output.</param>
    /// <param name="path">Published name.</param>
    /// <param name="options">Statement settings.</param>
    /// <returns>Optional encoder leaving the staged file open.</returns>
    internal static Stream? Encode(Stream file, string path, SqlTransferOptions options) =>
        Resolve(path, options) switch
        {
            ParquetCompression.Gzip => new GZipStream(file, CompressionLevel.Fastest, leaveOpen: true),
            ParquetCompression.Zstandard => TextCodec.ZstandardEncoder(file),
            _ => null,
        };

    /// <summary>Resolves an explicit text codec before looking at the file extension.</summary>
    /// <param name="path">File name.</param>
    /// <param name="options">Statement settings.</param>
    /// <returns>Transport codec.</returns>
    internal static ParquetCompression Resolve(string path, SqlTransferOptions options) =>
        options.Format == SqlTransferFormat.Parquet ? ParquetCompression.Uncompressed : options.TextCompression ?? Suffix(path);

    /// <summary>Identifies empty gzip exports requiring a complete zero-length member on .NET 10.</summary>
    /// <param name="options">Output dialect.</param>
    /// <param name="path">Publication path.</param>
    /// <returns>Whether a zero-row result has no header or JSON array delimiters.</returns>
    internal static bool EmptyGzip(SqlTransferOptions options, string path) =>
        Resolve(path, options) == ParquetCompression.Gzip && (options.Format == SqlTransferFormat.Csv ? !options.Header : !options.Array);

    /// <summary>Detects a supported compression suffix without allocating a normalized name.</summary>
    /// <param name="path">File name.</param>
    /// <returns>Transport codec.</returns>
    private static ParquetCompression Suffix(string path)
    {
        if (path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
        {
            return ParquetCompression.Gzip;
        }

        return path.EndsWith(".zst", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".zstd", StringComparison.OrdinalIgnoreCase)
            ? ParquetCompression.Zstandard
            : ParquetCompression.Uncompressed;
    }
}

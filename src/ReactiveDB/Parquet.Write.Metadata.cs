// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Parquet writer options and ordered file metadata.</summary>
public static partial class Parquet
{
    /// <summary>Maximum collection or binary field length supported by the compact reader.</summary>
    private const int WriteMetadataLimit = 1_048_576;

    /// <summary>Writes flat columns with page encoding choices and ordered file metadata.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Ordered column names and CLR types.</param>
    /// <param name="destination">Writable caller-owned stream.</param>
    /// <param name="options">Page and metadata choices, snapshotted before consuming rows.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">Schema, stream, metadata key or row is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The codec is unknown or the group size exceeds the supported range.</exception>
    public static ValueTask<long> WriteAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        Stream destination,
        ParquetWriteOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var fields = new List<ParquetField>();
        foreach (var column in schema)
        {
            fields.Add(ParquetField.Scalar(column.Key, column.Value));
        }

        return WriteFieldsAsync(rows, fields, destination, options, cancellationToken);
    }

    /// <summary>Writes declared fields with page encoding choices and ordered file metadata.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Ordered top-level fields.</param>
    /// <param name="destination">Writable caller-owned stream.</param>
    /// <param name="options">Page and metadata choices, snapshotted before consuming rows.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">Schema, stream, metadata key or row is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The codec is unknown or the group size exceeds the supported range.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteFieldsAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyList<ParquetField> schema,
        Stream destination,
        ParquetWriteOptions options,
        CancellationToken cancellationToken) => WriteFieldsAsync(rows, schema, destination, options, ParquetWriteLimits.Default, cancellationToken);

    /// <summary>Writes declared fields within explicit size bounds.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Ordered top-level fields.</param>
    /// <param name="destination">Writable caller-owned stream.</param>
    /// <param name="options">Page and metadata choices, snapshotted before consuming rows.</param>
    /// <param name="limits">Size bounds.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The codec is unknown or the group size exceeds the supported range.</exception>
    internal static ValueTask<long> WriteFieldsAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyList<ParquetField> schema,
        Stream destination,
        ParquetWriteOptions options,
        ParquetWriteLimits limits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        WriteValidatePageOptions(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.RowGroupSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.RowGroupSize, ReadMaximumGroupRows);
        ArgumentOutOfRangeException.ThrowIfNegative(options.BloomFilterBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.BloomFilterBytes, BloomBitsetLimit);
        if (options.BloomFilterBytes % BloomBlockBytes != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Bloom filter size must be a multiple of 32 bytes.");
        }

        WriteValidate(rows, destination, options.Compression);
        var fields = ParquetField.Distinct(schema);
        cancellationToken.ThrowIfCancellationRequested();
        var metadata = WriteMetadata(options.KeyValueMetadata);
        var encoding = (options.Compression, options.WritePageChecksums, options.DictionaryEncoding, metadata, options.BloomFilterBytes);
        if (options.PageSize != ParquetWriteLimits.Default.PageTarget)
        {
            limits = limits with { PageTarget = options.PageSize, PageSplit = Math.Max(options.PageSize, limits.PageSplit) };
        }

        return WritePlannedAsync(rows, fields, destination, encoding, (options.RowGroupSize, limits), cancellationToken, (options.Encryption, options.PageVersion, options.CompressionLevel));
    }

    /// <summary>Validates public page settings before output or row enumeration.</summary>
    /// <param name="options">Requested settings.</param>
    /// <exception cref="ArgumentOutOfRangeException">A target, version or codec level is invalid.</exception>
    internal static void WriteValidatePageOptions(ParquetWriteOptions options)
    {
        const int maximumTarget = 33_554_432;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.PageSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.PageSize, maximumTarget);
        if (options.PageVersion is not (1 or WriteValue2))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Page version must be 1 or 2.");
        }

        if (options.CompressionLevel is not { } level)
        {
            return;
        }

        const int gzipMaximum = 9;
        const int brotliMaximum = 11;
        const int zstandardMaximum = 22;
        var valid = options.Compression switch
        {
            ParquetCompression.Gzip => level is >= 0 and <= gzipMaximum,
            ParquetCompression.Brotli => level is >= 0 and <= brotliMaximum,
            ParquetCompression.Zstandard => level is >= 1 and <= zstandardMaximum,
            _ => false,
        };
        if (!valid)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Compression level is invalid for the selected codec.");
        }
    }

    /// <summary>Validates and snapshots file entries into compact structures.</summary>
    /// <param name="entries">Ordered entries.</param>
    /// <returns>Encoded entries.</returns>
    /// <exception cref="ArgumentNullException">Entries or a key are null.</exception>
    /// <exception cref="ArgumentException">An entry count or field length exceeds the reader limit.</exception>
    /// <exception cref="EncoderFallbackException">A key contains invalid Unicode.</exception>
    private static List<byte[]> WriteMetadata(IReadOnlyList<KeyValuePair<string, byte[]?>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count > WriteMetadataLimit)
        {
            throw new ArgumentException("Metadata entry count exceeds the compact reader limit.", nameof(entries));
        }

        var result = new List<byte[]>(entries.Count);
        var utf8 = new UTF8Encoding(false, true);
        foreach (var entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry.Key);
            var key = utf8.GetBytes(entry.Key);
            if (key.Length > WriteMetadataLimit || entry.Value?.Length > WriteMetadataLimit)
            {
                throw new ArgumentException("Metadata key or value exceeds the compact reader limit.", nameof(entries));
            }

            var item = new WriteCompact();
            item.Bytes(1, key);
            if (entry.Value is { } value)
            {
                item.Bytes(WriteValue2, value);
            }

            result.Add(item.Finish());
        }

        return result;
    }
}

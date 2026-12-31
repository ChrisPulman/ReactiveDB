// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Page encoding and file metadata choices for a Parquet writer.</summary>
[System.Diagnostics.DebuggerDisplay("Compression = {Compression}")]
public sealed class ParquetWriteOptions
{
    /// <summary>Gets optional modular encryption credentials and authenticated file identity.</summary>
    public ParquetEncryptionWriteOptions? Encryption { get; init; }

    /// <summary>Gets the maximum number of rows buffered per row group. Must be positive; defaults to 1024.</summary>
    public int RowGroupSize { get; init; } = 1024;

    /// <summary>Gets the page codec, defaulting to uncompressed.</summary>
    public ParquetCompression Compression { get; init; }

    /// <summary>Gets the estimated page byte target, from 1 through 33,554,432. Defaults to 8,388,608.</summary>
    /// <remarks>Pages normally end at row boundaries; a large row or value can exceed this target within the reader's limits.</remarks>
    public int PageSize { get; init; } = 8_388_608;

    /// <summary>Gets the data page version, either 1 (the default) or 2.</summary>
    /// <remarks>Version 2 never splits rows. A row exceeding the hard page limit raises <see cref="ArgumentException"/>.</remarks>
    public int PageVersion { get; init; } = 1;

    /// <summary>Gets an optional codec level: Gzip 0–9, Brotli 0–11 or Zstandard 1–22.</summary>
    /// <remarks>Null preserves the codec's existing default. Other codecs reject an explicit level.</remarks>
    public int? CompressionLevel { get; init; }

    /// <summary>Gets a value indicating whether stored page bodies carry CRC32 checksums.</summary>
    public bool WritePageChecksums { get; init; }

    /// <summary>Gets a value indicating whether repeated string leaves use dictionaries.</summary>
    public bool DictionaryEncoding { get; init; }

    /// <summary>Gets ordered file entries. Duplicate and empty keys are preserved; null values are absent and empty arrays are present empty values.</summary>
    /// <remarks>Entries and binary values are copied before row enumeration. Keys must be nonnull, valid Unicode text.</remarks>
    public IReadOnlyList<KeyValuePair<string, byte[]?>> KeyValueMetadata { get; init; } = [];

    /// <summary>Gets or initializes the split-block Bloom filter size per non-Boolean column chunk.</summary>
    /// <remarks>Zero disables filters. Otherwise use a multiple of 32 bytes up to 128 MiB.</remarks>
    public int BloomFilterBytes { get; init; }
}

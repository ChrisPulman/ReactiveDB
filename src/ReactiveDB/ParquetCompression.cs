// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Parquet page compression codecs.</summary>
public enum ParquetCompression
{
    /// <summary>Uncompressed pages.</summary>
    Uncompressed = 0,
    /// <summary>Raw Snappy blocks.</summary>
    Snappy = 1,
    /// <summary>Gzip members.</summary>
    Gzip = 2,
    /// <summary>Brotli compressed pages.</summary>
    Brotli = 3,
    /// <summary>Raw LZ4 blocks.</summary>
    Lz4Raw = 4,
    /// <summary>Zstandard frames.</summary>
    Zstandard = 5,
}

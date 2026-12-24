// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compression codecs supported by the ORC writer.</summary>
public enum OrcCompression
{
    /// <summary>Uncompressed streams.</summary>
    None = 0,

    /// <summary>Raw DEFLATE compressed blocks.</summary>
    Zlib = 1,

    /// <summary>Raw Snappy compressed blocks.</summary>
    Snappy = 2,

    /// <summary>Raw LZO blocks.</summary>
    Lzo = 3,

    /// <summary>Raw LZ4 compressed blocks.</summary>
    Lz4 = 4,

    /// <summary>Zstandard compressed blocks.</summary>
    Zstandard = 5,
}

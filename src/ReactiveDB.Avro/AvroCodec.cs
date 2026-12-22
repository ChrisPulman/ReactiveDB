// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compression codec for Avro object container blocks.</summary>
public enum AvroCodec
{
    /// <summary>Uncompressed blocks.</summary>
    None = 0,

    /// <summary>Raw DEFLATE compression.</summary>
    Deflate = 1,

    /// <summary>Snappy compression with an Avro checksum.</summary>
    Snappy = 2,

    /// <summary>Zstandard compression.</summary>
    Zstandard = 3,
}

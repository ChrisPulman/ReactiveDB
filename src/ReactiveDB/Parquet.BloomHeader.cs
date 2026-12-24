// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Writes standard Parquet Bloom filter headers.</summary>
public static partial class Parquet
{
    /// <summary>Encodes the split-block, xxHash and uncompressed Bloom header.</summary>
    /// <param name="byteCount">Size of the filter bitset.</param>
    /// <returns>Compact protocol header bytes.</returns>
    private static byte[] WriteBloomHeader(int byteCount)
    {
        var empty = new WriteCompact().Finish();
        var union = new WriteCompact();
        union.Struct(1, empty);
        var selected = union.Finish();
        var header = new WriteCompact();
        header.Int(1, byteCount);
        header.Struct(WriteValue2, selected);
        header.Struct(WriteValue3, selected);
        header.Struct(WriteValue4, selected);
        return header.Finish();
    }
}

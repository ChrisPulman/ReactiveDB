// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Decodes bounded raw Snappy blocks used by Parquet pages.</summary>
internal static class ParquetSnappy
{
    /// <summary>Decodes a raw block within the supplied allocation bound.</summary>
    /// <param name="compressed">Raw compressed block.</param>
    /// <param name="maximumOutputLength">Maximum permitted allocation.</param>
    /// <returns>Decoded bytes.</returns>
    internal static byte[] Decompress(byte[] compressed, int maximumOutputLength)
    {
        ArgumentNullException.ThrowIfNull(compressed);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumOutputLength);
        return RawSnappy.Decompress(compressed, maximumOutputLength);
    }
}

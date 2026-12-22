// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Encodes a raw Snappy page with a fixed-size match table.</summary>
internal static class ParquetSnappyEncoder
{
    /// <summary>Encodes one complete block.</summary>
    /// <param name="body">Uncompressed page.</param>
    /// <returns>A raw Snappy block including its length prefix.</returns>
    /// <exception cref="ArgumentNullException">The page is null.</exception>
    internal static byte[] Compress(byte[] body)
    {
        ArgumentNullException.ThrowIfNull(body);
        using var output = new MemoryStream(body.Length);
        RawSnappyEncoder.Compress(body.AsSpan(), output);
        return output.ToArray();
    }
}

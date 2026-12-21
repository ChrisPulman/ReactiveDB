// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Constructs wide variable and fixed binary IPC streams, including malformed values.</summary>
internal static class ArrowWideFixture
{
    /// <summary>Builds a nullable field and its single record batch.</summary>
    /// <param name="kind">IPC type tag: 19 for large binary, 20 for large UTF-8, or 15 for fixed binary.</param>
    /// <param name="rows">Declared row count.</param>
    /// <param name="data">Unmodified physical data bytes.</param>
    /// <param name="offsets">Optional physical 64-bit offsets.</param>
    /// <param name="width">Optional fixed binary byte width metadata.</param>
    /// <param name="validity">Optional validity bitmap.</param>
    /// <param name="nullCount">Declared null count.</param>
    /// <returns>The schema and batch stream bytes.</returns>
    internal static byte[] Stream(byte kind, int rows, byte[] data, long[]? offsets = null, int? width = null, byte[]? validity = null, int nullCount = 0)
    {
        const int typeField = 3;
        const byte fixedBinary = 15;
        var field = Field("v", kind, true);
        if (width.HasValue)
        {
            ((SortedDictionary<int, object>)field[typeField]).Add(0, width.Value);
        }

        List<byte> body = [];
        List<long> buffers = [];
        AppendBuffer(body, buffers, validity ?? []);
        if (kind != fixedBinary)
        {
            var offsetBytes = new byte[(offsets?.Length ?? 0) * sizeof(long)];
            if (offsets is not null)
            {
                for (var index = 0; index < offsets.Length; index++)
                {
                    BinaryPrimitives.WriteInt64LittleEndian(offsetBytes.AsSpan(index * sizeof(long)), offsets[index]);
                }
            }

            AppendBuffer(body, buffers, offsetBytes);
        }

        AppendBuffer(body, buffers, data);
        return [.. SchemaFrame(field), .. BatchFrame(Batch(rows, [rows, nullCount], [.. buffers]), [.. body])];
    }

    /// <summary>Appends a physical buffer with eight-byte padding and its unpadded descriptor.</summary>
    /// <param name="body">Batch body bytes.</param>
    /// <param name="buffers">Buffer offset and length pairs.</param>
    /// <param name="bytes">Physical buffer bytes.</param>
    private static void AppendBuffer(List<byte> body, List<long> buffers, byte[] bytes)
    {
        buffers.Add(body.Count);
        buffers.Add(bytes.Length);
        body.AddRange(bytes);
        while (body.Count % sizeof(long) != 0)
        {
            body.Add(0);
        }
    }
}

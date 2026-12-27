// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Hashing;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Frames deletion bitmaps for both lakehouse formats. These files are not independent fixtures.</summary>
internal static class DeletionBitmapFixture
{
    /// <summary>Bytes of a 32-bit value.</summary>
    private const int WordSize = 4;

    /// <summary>Adds the length and checksum that both formats require.</summary>
    /// <param name="data">Bitmap with its identifier.</param>
    /// <returns>The frame.</returns>
    internal static byte[] Frame(byte[] data)
    {
        var frame = new byte[data.Length + WordSize + WordSize];
        BinaryPrimitives.WriteInt32BigEndian(frame, data.Length);
        data.CopyTo(frame, WordSize);
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(data.Length + WordSize), Crc32.HashToUInt32(data));
        return frame;
    }

    /// <summary>Wraps a deletion vector in a Puffin file.</summary>
    /// <param name="frame">Deletion vector frame.</param>
    /// <param name="footer">Footer JSON.</param>
    /// <returns>The file.</returns>
    internal static byte[] Puffin(byte[] frame, string footer)
    {
        var magic = "PFA1"u8.ToArray();
        var payload = Encoding.UTF8.GetBytes(footer);
        var size = new byte[WordSize];
        BinaryPrimitives.WriteInt32LittleEndian(size, payload.Length);
        return [.. magic, .. frame, .. magic, .. payload, .. size, .. new byte[WordSize], .. magic];
    }

    /// <summary>Reads a numbered table through one format and finds the deleted positions.</summary>
    /// <param name="format">Lakehouse format.</param>
    /// <param name="frame">Deletion vector frame.</param>
    /// <param name="cardinality">Declared cardinality.</param>
    /// <param name="rowCount">Rows in the data file.</param>
    /// <returns>Deleted positions.</returns>
    internal static async Task<int[]> DeletedAsync(string format, byte[] frame, long cardinality, int rowCount)
    {
        var rows = format == "delta" ? await DeltaAsync(frame, cardinality, rowCount) : await IcebergAsync(frame, cardinality, rowCount);
        var deleted = new List<int>();
        var expected = 0;
        await foreach (var row in rows)
        {
            var value = (int)row["n"]!;
            while (expected < value)
            {
                deleted.Add(expected);
                expected++;
            }

            expected++;
        }

        for (; expected < rowCount; expected++)
        {
            deleted.Add(expected);
        }

        return [.. deleted];
    }

    /// <summary>Creates a Delta table with a vector file.</summary>
    /// <param name="frame">Deletion vector frame.</param>
    /// <param name="cardinality">Declared cardinality.</param>
    /// <param name="rowCount">Rows in the data file.</param>
    /// <returns>Table rows.</returns>
    private static async Task<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> DeltaAsync(byte[] frame, long cardinality, int rowCount)
    {
        var vector = $$"""{"storageType":"u","pathOrInlineDv":"{{DeltaLogFixture.VectorLocation}}","offset":1,"sizeInBytes":{{frame.Length - WordSize - WordSize}},"cardinality":{{cardinality}}}""";
        var table = await DeltaLogFixture.NumbersAsync(rowCount, DeltaLogFixture.Protocol, DeltaLogFixture.Metadata, DeltaLogFixture.AddVector(vector));
        table.Files[DeltaLogFixture.VectorPath] = [1, .. frame];
        return (await DeltaLogFixture.LoadAsync(table)).ReadAsync(table.Resolve, CancellationToken.None);
    }

    /// <summary>Creates an Iceberg table with a Puffin file.</summary>
    /// <param name="frame">Deletion vector frame.</param>
    /// <param name="cardinality">Declared cardinality.</param>
    /// <param name="rowCount">Rows in the data file.</param>
    /// <returns>Table rows.</returns>
    private static async Task<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> IcebergAsync(byte[] frame, long cardinality, int rowCount)
    {
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(rowCount);
        table.AddVector(frame, cardinality);
        return await table.OpenAsync(new());
    }
}

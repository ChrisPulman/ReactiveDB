// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Validated block locations and writer metadata for an Avro container.</summary>
[System.Diagnostics.DebuggerDisplay("Blocks = {Blocks.Count}, Records = {RecordCount}")]
public sealed class AvroFileIndex
{
    /// <summary>Initializes a new instance of the <see cref="AvroFileIndex"/> class.</summary>
    /// <param name="codec">Validated container codec.</param>
    /// <param name="schema">Owned encoded writer schema.</param>
    /// <param name="sync">Owned synchronization marker.</param>
    /// <param name="length">Length of the indexed file.</param>
    /// <param name="blocks">Owned block locations in file order.</param>
    /// <param name="recordCount">Total records.</param>
    internal AvroFileIndex(AvroCodec codec, byte[] schema, byte[] sync, long length, AvroBlock[] blocks, long recordCount)
    {
        Codec = codec;
        Schema = schema;
        Sync = sync;
        WriterSchema = Encoding.UTF8.GetString(schema);
        Length = length;
        Blocks = Array.AsReadOnly(blocks);
        RecordCount = recordCount;
    }

    /// <summary>Gets the container block codec.</summary>
    public AvroCodec Codec { get; }

    /// <summary>Gets the writer schema as JSON text.</summary>
    public string WriterSchema { get; }

    /// <summary>Gets the indexed file length in bytes.</summary>
    public long Length { get; }

    /// <summary>Gets block locations in file order.</summary>
    public IReadOnlyList<AvroBlock> Blocks { get; }

    /// <summary>Gets the total number of records.</summary>
    public long RecordCount { get; }

    /// <summary>Gets the owned encoded writer schema.</summary>
    internal byte[] Schema { get; }

    /// <summary>Gets the owned synchronization marker.</summary>
    internal byte[] Sync { get; }

    /// <summary>Finds the block containing a valid record index.</summary>
    /// <param name="record">Zero-based record index in the indexed file.</param>
    /// <returns>Zero-based block index.</returns>
    internal int FindBlock(long record)
    {
        var low = 0;
        var high = Blocks.Count - 1;
        while (low < high)
        {
            var middle = low + ((high - low + 1) >> 1);
            if (Blocks[middle].FirstRecord <= record)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }
}

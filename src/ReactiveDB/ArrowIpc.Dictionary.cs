// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Managed IPC dictionary decoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Dictionary message delta flag.</summary>
    private const int DeltaField = 2;

    /// <summary>Loads one batch of dictionary values.</summary>
    /// <param name="header">Dictionary header.</param>
    /// <param name="body">Dictionary buffers.</param>
    /// <param name="fields">Logical schema.</param>
    /// <param name="dictionaries">Values in this reader.</param>
    /// <param name="fileBlock">Zero-based dictionary block number for files, null for streams.</param>
    /// <param name="budget">Remaining dictionary allowance.</param>
    /// <exception cref="FormatException">Invalid dictionary lifecycle.</exception>
    private static void ReadDictionary(ArrowFlatTable header, byte[] body, ArrowIpcField[] fields, Dictionary<long, List<object?>> dictionaries, int? fileBlock, ReadBudget budget)
    {
        var id = header.ReadInt64(0);
        var field = DictionaryField(fields, id);
        var batch = header.ReadTable(1) ?? throw new FormatException("Arrow dictionary has no record batch.");
        var delta = header.ReadBool(DeltaField);
        var previous = dictionaries.GetValueOrDefault(id);
        if (delta && previous is null)
        {
            throw new FormatException("Arrow dictionary delta has no base dictionary.");
        }

        if (fileBlock.HasValue && !delta && previous is not null)
        {
            throw new FormatException($"Arrow dictionary batch {fileBlock} cannot replace dictionary {id} in a file.");
        }

        var values = delta ? previous! : [];
        CheckDictionaryLength(values.Count, batch.ReadInt64(BatchLengthField));
        var (_, columns) = ReadBatch(batch, body, [field], null, 0, budget, dictionary: true);
        values.AddRange(columns[0]);
        dictionaries[id] = values;
    }

    /// <summary>Rejects oversized deltas before allocating decoded buffers.</summary>
    /// <param name="count">Existing size.</param>
    /// <param name="added">New value count.</param>
    /// <exception cref="FormatException">Oversized dictionary.</exception>
    private static void CheckDictionaryLength(int count, long added)
    {
        if (added > MaximumBatchRows - count)
        {
            throw new FormatException("Arrow dictionary exceeds the supported value count.");
        }
    }

    /// <summary>Checks shared value types and removes the index encoding from the value schema.</summary>
    /// <param name="fields">Logical schema.</param>
    /// <param name="id">Dictionary identifier.</param>
    /// <returns>Value schema.</returns>
    /// <exception cref="FormatException">Missing or inconsistent dictionary type.</exception>
    private static ArrowIpcField DictionaryField(ArrowIpcField[] fields, long id)
    {
        ArrowIpcField? match = null;
        foreach (var field in fields)
        {
            if (field.DictionaryId != id)
            {
                continue;
            }

            if (match is { } other && !(field.ByteWidth, field.Signed, field.Floating, field.TemporalKind, field.Unit, field.TimeZone,
                field.LargeOffsets, field.FixedBinaryWidth, field.DecimalType, field.IntervalUnit, field.IsNullType, field.IsView)
                .Equals((other.ByteWidth, other.Signed, other.Floating, other.TemporalKind, other.Unit, other.TimeZone,
                other.LargeOffsets, other.FixedBinaryWidth, other.DecimalType, other.IntervalUnit, other.IsNullType, other.IsView)))
            {
                throw new FormatException("Shared Arrow dictionary fields have incompatible value types.");
            }

            match = field with { DictionaryId = null, Nullable = true };
        }

        return match ?? throw new FormatException("Arrow dictionary identifier is absent from the schema.");
    }

    /// <summary>Resolves each valid index without boxing it.</summary>
    /// <param name="validity">Validity bitmap.</param>
    /// <param name="data">Integer buffer.</param>
    /// <param name="rows">Row count.</param>
    /// <param name="field">Index schema.</param>
    /// <param name="values">Current dictionary values.</param>
    /// <param name="ordinal">Zero-based record batch number.</param>
    /// <returns>Resolved column.</returns>
    /// <exception cref="FormatException">Invalid index or missing dictionary.</exception>
    private static object?[] ReadIndices(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> data, int rows, in ArrowIpcField field, List<object?>? values, long ordinal)
    {
        var width = field.IndexWidth;
        if (data.Length < (long)rows * width)
        {
            throw new FormatException("Arrow dictionary index buffer is too short.");
        }

        var limit = field.IndexSigned ? 1UL << ((width * BitsPerByte) - 1) : ulong.MaxValue;
        var count = Math.Min(limit, (ulong)(values?.Count ?? 0));
        var result = new object?[rows];
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(validity.Span, row))
            {
                continue;
            }

            var bytes = data.Span[(row * width)..];
            var offset = width switch
            {
                sizeof(byte) => bytes[0],
                sizeof(short) => BinaryPrimitives.ReadUInt16LittleEndian(bytes),
                sizeof(int) => BinaryPrimitives.ReadUInt32LittleEndian(bytes),
                _ => BinaryPrimitives.ReadUInt64LittleEndian(bytes),
            };
            if (offset >= count)
            {
                throw new FormatException($"Arrow record batch {ordinal}, field '{field.Name}', row {row} has an invalid index for dictionary {field.DictionaryId}.");
            }

            result[row] = values![(int)offset];
        }

        return result;
    }
}

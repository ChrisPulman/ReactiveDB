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
        var (_, columns) = ReadBatch(batch, body, [field], dictionaries, 0, budget, dictionary: true);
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
    private static ArrowIpcField DictionaryField(ArrowIpcField[] fields, long id) =>
        FindDictionaryField(fields, id) ?? throw new FormatException("Arrow dictionary identifier is absent from the schema.");

    /// <summary>Finds dictionary fields among descendants without requiring a match.</summary>
    /// <param name="fields">Fields to inspect.</param>
    /// <param name="id">Dictionary identifier.</param>
    /// <returns>The normalized matching value field, if present.</returns>
    private static ArrowIpcField? FindDictionaryField(ArrowIpcField[] fields, long id)
    {
        ArrowIpcField? match = null;
        foreach (var field in fields)
        {
            if (field.DictionaryId == id)
            {
                MergeDictionaryField(ref match, field);
            }

            if (field.Nested is { } layout && FindDictionaryField(layout.Children, id) is { } child)
            {
                MergeDictionaryField(ref match, child);
            }
        }

        return match;
    }

    /// <summary>Validates shared logical types independently of root names and index types.</summary>
    /// <param name="match">The matching value field.</param>
    /// <param name="field">The next matching field.</param>
    /// <exception cref="FormatException">Shared value types differ.</exception>
    private static void MergeDictionaryField(ref ArrowIpcField? match, in ArrowIpcField field)
    {
        var value = field with { Name = string.Empty, DictionaryId = null, Nullable = true, IndexWidth = 0, IndexSigned = false };
        if (match is { } other && value != other)
        {
            throw new FormatException("Shared Arrow dictionary fields have incompatible value types.");
        }

        match = value;
    }

    /// <summary>Resolves each valid index without boxing it.</summary>
    /// <param name="validity">Validity bitmap.</param>
    /// <param name="data">Integer buffer.</param>
    /// <param name="rows">Row count.</param>
    /// <param name="field">Index schema.</param>
    /// <param name="context">Current dictionaries and whether to defer child index resolution.</param>
    /// <param name="ordinal">Zero-based record batch number.</param>
    /// <param name="remaining">Remaining mutable value expansion allowance.</param>
    /// <returns>Resolved column.</returns>
    /// <exception cref="FormatException">Invalid index or missing dictionary.</exception>
    private static object?[] ReadIndices(
        ReadOnlyMemory<byte> validity,
        ReadOnlyMemory<byte> data,
        int rows,
        in ArrowIpcField field,
        (Dictionary<long, List<object?>>? Values, bool Deferred) context,
        long ordinal,
        ref long remaining)
    {
        var width = field.IndexWidth;
        if (data.Length < (long)rows * width)
        {
            throw new FormatException("Arrow dictionary index buffer is too short.");
        }

        var id = field.DictionaryId!.Value;
        var values = context.Values?.GetValueOrDefault(id);
        var count = DictionaryIndexLimit(field.IndexSigned, width, context.Deferred, values);
        var result = new object?[rows];
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(validity.Span, row))
            {
                continue;
            }

            var offset = ReadDictionaryOffset(data.Span[(row * width)..], width);
            if (offset >= count)
            {
                throw new FormatException($"Arrow record batch {ordinal}, field '{field.Name}', row {row} has an invalid index for dictionary {field.DictionaryId}.");
            }

            result[row] = context.Deferred
                ? new DictionaryIndex(id, (int)offset, field.Name, ordinal)
                : CopyNested(values![(int)offset], ref remaining, context.Values);
        }

        return result;
    }

    /// <summary>Bounds an encoded index by its signed range and the available dictionary length.</summary>
    /// <param name="signed">Whether the index is signed.</param>
    /// <param name="width">Index width in bytes.</param>
    /// <param name="deferred">Whether the child dictionary will resolve later.</param>
    /// <param name="values">The active dictionary values, when available.</param>
    /// <returns>The exclusive bound for a valid index.</returns>
    private static ulong DictionaryIndexLimit(bool signed, int width, bool deferred, List<object?>? values)
    {
        var limit = signed ? 1UL << ((width * BitsPerByte) - 1) : ulong.MaxValue;
        return Math.Min(limit, deferred ? MaximumBatchRows : (ulong)(values?.Count ?? 0));
    }

    /// <summary>Reads an unsigned index representation for bounds checking.</summary>
    /// <param name="bytes">Bytes beginning at the index.</param>
    /// <param name="width">Validated index width.</param>
    /// <returns>The raw index representation.</returns>
    private static ulong ReadDictionaryOffset(ReadOnlySpan<byte> bytes, int width) => width switch
    {
        sizeof(byte) => bytes[0],
        sizeof(short) => BinaryPrimitives.ReadUInt16LittleEndian(bytes),
        sizeof(int) => BinaryPrimitives.ReadUInt32LittleEndian(bytes),
        _ => BinaryPrimitives.ReadUInt64LittleEndian(bytes),
    };
}

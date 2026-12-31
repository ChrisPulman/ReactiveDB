// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Divides buffered columns into pages that the reader accepts.</summary>
public static partial class Parquet
{
    /// <summary>Estimated bytes of the repetition and definition level of one entry. Encoded levels need at most half of it.</summary>
    private const int WriteEntryBytes = 4;

    /// <summary>Largest schema path that the reader accepts below the root.</summary>
    private const int WriteMaximumDepth = 63;

    /// <summary>Schema argument name in errors.</summary>
    private const string WriteSchemaName = "schema";

    /// <summary>Gets the row and size bounds of the overloads without writer options.</summary>
    private static (int Rows, ParquetWriteLimits Limits) WriteDefaultBounds => (WriteValue1024, ParquetWriteLimits.Default);

    /// <summary>Rejects a schema outside the limits of the reader before output starts.</summary>
    /// <param name="nodes">Planned top-level fields.</param>
    /// <param name="leaves">Planned leaves.</param>
    /// <exception cref="ArgumentException">The schema has too many elements, is too deep or has a name that is too long.</exception>
    private static void WriteSchemaLimits(WriteNode[] nodes, List<WriteLeaf> leaves)
    {
        var elements = 1;
        foreach (var node in nodes)
        {
            elements += WriteCountElements(node);
        }

        if (elements > ReadMaximumSchemaElements)
        {
            throw new ArgumentException($"The Parquet schema has {elements} elements. The limit is {ReadMaximumSchemaElements}.", WriteSchemaName);
        }

        foreach (var leaf in leaves)
        {
            if (leaf.Path.Length > WriteMaximumDepth)
            {
                throw new ArgumentException($"The Parquet schema has {leaf.Path.Length} nested levels. The limit is {WriteMaximumDepth}.", WriteSchemaName);
            }
        }
    }

    /// <summary>Counts the schema elements of one field.</summary>
    /// <param name="node">Planned field.</param>
    /// <returns>Element count, including the repeated group of a collection.</returns>
    /// <exception cref="ArgumentException">A field name is too long.</exception>
    private static int WriteCountElements(WriteNode node)
    {
        if (Encoding.UTF8.GetByteCount(node.Field.Name) > WriteMetadataLimit)
        {
            throw new ArgumentException($"A Parquet field name exceeds the limit of {WriteMetadataLimit} bytes.", WriteSchemaName);
        }

        var count = node.Field.Kind is ParquetFieldKind.List or ParquetFieldKind.Map ? WriteValue2 : 1;
        foreach (var child in node.Children)
        {
            count += WriteCountElements(child);
        }

        return count;
    }

    /// <summary>Selects the next page, preserving every row boundary for version 2.</summary>
    /// <param name="leaf">Buffered leaf.</param>
    /// <param name="previous">Previous page, or the default value for the first page.</param>
    /// <param name="dictionary">Whether the page stores dictionary indices.</param>
    /// <param name="limits">Page bounds.</param>
    /// <param name="rowBoundary">Whether every page must begin at a row boundary.</param>
    /// <returns>At least one entry. A version 2 row or a single value can exceed the split target.</returns>
    private static WritePage WriteNextPage(WriteLeaf leaf, WritePage previous, bool dictionary, ParquetWriteLimits limits, bool rowBoundary)
    {
        var total = leaf.Definitions.Count;
        var estimate = dictionary ? (long)total * (WriteEntryBytes + sizeof(uint)) : leaf.Size;
        if (estimate <= limits.PageTarget)
        {
            return new(0, total, 0, leaf.Values.Count, leaf.ValueBytes);
        }

        var end = previous.End;
        var value = previous.ValueEnd;
        long bytes = 0;
        long size = 0;
        while (end < total)
        {
            var present = leaf.IsPresent(end);
            var cost = present ? WriteValueCost(leaf, value, dictionary) : 0;
            size += cost + WriteEntryBytes;
            if (end > previous.End && WritePageBoundary(leaf.Repetitions[end], size, rowBoundary, limits))
            {
                break;
            }

            bytes += cost;
            value += present ? 1 : 0;
            end++;
        }

        return new(previous.End, end, previous.ValueEnd, value, bytes);
    }

    /// <summary>Determines whether the next entry begins another page.</summary>
    /// <param name="repetition">Repetition level of the next entry.</param>
    /// <param name="size">Estimated bytes including the next entry.</param>
    /// <param name="rowBoundary">Whether repeated rows must remain complete.</param>
    /// <param name="limits">Soft page targets.</param>
    /// <returns>Whether to finish the current page before the entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool WritePageBoundary(uint repetition, long size, bool rowBoundary, ParquetWriteLimits limits) =>
        repetition == 0 ? size > limits.PageTarget : !rowBoundary && size > limits.PageSplit;

    /// <summary>Estimates the page bytes of one nonnull value.</summary>
    /// <param name="leaf">Buffered leaf.</param>
    /// <param name="value">Value index.</param>
    /// <param name="dictionary">Whether the page stores dictionary indices.</param>
    /// <returns>Largest encoded size.</returns>
    private static long WriteValueCost(WriteLeaf leaf, int value, bool dictionary) => dictionary ? sizeof(uint) : leaf.Measure(leaf.Values[value]);

    /// <summary>Encodes the levels and values of one page into a buffer of the exact size.</summary>
    /// <param name="leaf">Buffered leaf.</param>
    /// <param name="page">Selected entries.</param>
    /// <param name="dictionary">Dictionary of the column chunk, or null for plain values.</param>
    /// <param name="limit">Largest page.</param>
    /// <param name="rowBoundary">Whether a row must fit entirely in the page.</param>
    /// <returns>Uncompressed page body.</returns>
    /// <exception cref="ArgumentException">One value needs a larger page than the reader accepts.</exception>
    private static byte[] WriteBody(WriteLeaf leaf, WritePage page, WriteDictionaryPage? dictionary, int limit, bool rowBoundary)
    {
        var repetitions = WriteLevels(leaf.Repetitions, leaf.MaxRepetition, page);
        var definitions = WriteLevels(leaf.Definitions, leaf.MaxDefinition, page);
        var indices = dictionary is null ? [] : ParquetRle.Encode(dictionary.Indices[page.Value..page.ValueEnd], dictionary.Width);
        var plain = leaf.Physical.Id == 0 ? (page.ValueEnd - page.Value + WriteValue7) / WriteValue8 : page.Bytes;
        var size = repetitions.Length + definitions.Length + (dictionary is null ? plain : indices.Length + 1);
        if (size > limit)
        {
            throw WritePageTooLarge(leaf, size, limit, rowBoundary);
        }

        var body = new byte[size];
        repetitions.CopyTo(body, 0);
        definitions.CopyTo(body, repetitions.Length);
        var target = body.AsSpan(repetitions.Length + definitions.Length);
        if (dictionary is null)
        {
            WritePlain(leaf, page, target);
        }
        else
        {
            target[0] = (byte)dictionary.Width;
            indices.CopyTo(target[1..]);
        }

        return body;
    }

    /// <summary>Encodes one level stream of a page.</summary>
    /// <param name="levels">Buffered levels.</param>
    /// <param name="maximum">Largest level of the leaf.</param>
    /// <param name="page">Selected entries.</param>
    /// <returns>Length-prefixed levels, or no bytes when the schema has no such level.</returns>
    private static byte[] WriteLevels(List<uint> levels, int maximum, WritePage page) => maximum == 0
        ? []
        : ParquetRle.Encode(CollectionsMarshal.AsSpan(levels)[page.Entry..page.End].ToArray(), WriteBitWidth(maximum), true);

    /// <summary>Encodes nonnull values with the PLAIN encoding.</summary>
    /// <param name="leaf">Buffered leaf with validated physical values.</param>
    /// <param name="page">Selected values.</param>
    /// <param name="target">Cleared destination of the exact size.</param>
    private static void WritePlain(WriteLeaf leaf, WritePage page, Span<byte> target)
    {
        var values = CollectionsMarshal.AsSpan(leaf.Values)[page.Value..page.ValueEnd];
        if (leaf.Physical.Id == 0)
        {
            for (var index = 0; index < values.Length; index++)
            {
                target[index / WriteValue8] |= (byte)(((bool)values[index] ? 1 : 0) << (index % WriteValue8));
            }

            return;
        }

        foreach (var value in values)
        {
            target = target[WriteValue(leaf, value, target)..];
        }
    }

    /// <summary>Encodes one value that is not Boolean.</summary>
    /// <param name="leaf">Buffered leaf.</param>
    /// <param name="value">Physical value.</param>
    /// <param name="target">Remaining destination.</param>
    /// <returns>Bytes written.</returns>
    private static int WriteValue(WriteLeaf leaf, object value, Span<byte> target)
    {
        switch (value)
        {
            case string text:
            {
                var count = Encoding.UTF8.GetBytes(text, target[sizeof(int)..]);
                BinaryPrimitives.WriteInt32LittleEndian(target, count);
                return count + sizeof(int);
            }

            case byte[] bytes:
            {
                var prefix = 0;
                if (leaf.Physical.Id == WriteValue6)
                {
                    BinaryPrimitives.WriteInt32LittleEndian(target, bytes.Length);
                    prefix = sizeof(int);
                }

                bytes.CopyTo(target[prefix..]);
                return prefix + bytes.Length;
            }

            case int number:
            {
                BinaryPrimitives.WriteInt32LittleEndian(target, number);
                return sizeof(int);
            }

            case long number:
            {
                BinaryPrimitives.WriteInt64LittleEndian(target, number);
                return sizeof(long);
            }

            case float number:
            {
                BinaryPrimitives.WriteSingleLittleEndian(target, number);
                return sizeof(float);
            }

            default:
            {
                BinaryPrimitives.WriteDoubleLittleEndian(target, (double)value);
                return sizeof(double);
            }
        }
    }

    /// <summary>Counts the buffered size of all leaves.</summary>
    /// <param name="leaves">Leaf buffers.</param>
    /// <returns>Estimated encoded bytes.</returns>
    private static long WriteBuffered(WriteLeaf[] leaves)
    {
        long size = 0;
        foreach (var leaf in leaves)
        {
            size += leaf.Size;
        }

        return size;
    }

    /// <summary>Creates the error for a value that no page can hold.</summary>
    /// <param name="leaf">Column.</param>
    /// <param name="size">Required bytes.</param>
    /// <param name="limit">Largest page.</param>
    /// <param name="rowBoundary">Whether the error concerns an entire version 2 row.</param>
    /// <returns>The exception.</returns>
    private static ArgumentException WritePageTooLarge(WriteLeaf leaf, long size, int limit, bool rowBoundary) =>
        new(
            $"Column '{leaf.Name}' has a {(rowBoundary ? "version 2 row" : "value")} that needs a Parquet page of {size} bytes. "
            + $"The limit is {limit} bytes for a stored or decompressed page.",
            "row");

    /// <summary>Creates the error for a row that no column chunk can hold.</summary>
    /// <param name="leaf">Column.</param>
    /// <param name="problem">Measured size and its limit.</param>
    /// <returns>The exception.</returns>
    private static ArgumentException WriteRowTooLarge(WriteLeaf leaf, string problem) =>
        new($"Column '{leaf.Name}' {problem} for one column of a row group.", "row");

    /// <summary>One page of a column chunk.</summary>
    /// <param name="Entry">First level entry.</param>
    /// <param name="End">Exclusive end of the level entries.</param>
    /// <param name="Value">First nonnull value.</param>
    /// <param name="ValueEnd">Exclusive end of the nonnull values.</param>
    /// <param name="Bytes">PLAIN bytes of the values. A Boolean counts as one byte.</param>
    private readonly record struct WritePage(int Entry, int End, int Value, int ValueEnd, long Bytes);

    /// <summary>The dictionary of one column chunk.</summary>
    /// <param name="Values">Distinct encoded values.</param>
    /// <param name="Indices">Dictionary position of each nonnull value.</param>
    /// <param name="Width">Bits of one index.</param>
    private sealed record WriteDictionaryPage(object[] Values, uint[] Indices, int Width);
}

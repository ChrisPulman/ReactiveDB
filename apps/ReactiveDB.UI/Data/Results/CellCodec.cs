// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;

namespace ReactiveDB.UI.Data.Results;

/// <summary>Encodes rows compactly. Each value starts with one byte that names its type.</summary>
internal static class CellCodec
{
    /// <summary>Largest nesting level kept as a collection.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Code of a missing value.</summary>
    private const byte Null = 0;

    /// <summary>Code of a list.</summary>
    private const byte List = 1;

    /// <summary>Code of named fields.</summary>
    private const byte Fields = 2;

    /// <summary>Code of map entries.</summary>
    private const byte Map = 3;

    /// <summary>Code of a wrapped value.</summary>
    private const byte Union = 4;

    /// <summary>Wrapper of an Avro union.</summary>
    private const byte AvroKind = 0;

    /// <summary>Wrapper of an ORC union.</summary>
    private const byte OrcKind = 1;

    /// <summary>Wrapper of an engine variant.</summary>
    private const byte VariantKind = 2;

    /// <summary>Code of the first type in <see cref="Formats"/>.</summary>
    private const byte FirstFormat = 5;

    /// <summary>Encodings in the order of their codes.</summary>
    private static readonly CellFormat[] Formats = [.. CellFormats.Scalars, .. CellFormats.Special];

    /// <summary>Codes by type.</summary>
    private static readonly FrozenDictionary<Type, byte> Codes = Formats.Index()
        .ToFrozenDictionary(static entry => entry.Item.Type, static entry => (byte)(entry.Index + FirstFormat));

    /// <summary>Encodes a row.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="row">Values.</param>
    internal static void Write(CellWriter writer, object?[] row)
    {
        writer.Unsigned((ulong)row.Length);
        foreach (var value in row)
        {
            Write(writer, value, 0);
        }
    }

    /// <summary>Decodes a row.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>Values of the same types, except that provider types without a public constructor become <see cref="StoredText"/>.</returns>
    internal static object?[] Read(ref CellReader reader)
    {
        var row = new object?[reader.Length()];
        for (var index = 0; index < row.Length; index++)
        {
            row[index] = ReadValue(ref reader);
        }

        return row;
    }

    /// <summary>Encodes a value.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Value.</param>
    /// <param name="depth">Current nesting.</param>
    private static void Write(CellWriter writer, object? value, int depth)
    {
        if (value is null)
        {
            writer.Byte(Null);
            return;
        }

        if (Codes.TryGetValue(value.GetType(), out var code))
        {
            writer.Byte(code);
            Formats[code - FirstFormat].Write(writer, value);
        }
        else if (depth == MaximumDepth || CellScalar.Text(value) is not null || !WriteCollection(writer, value, depth))
        {
            Write(writer, new StoredText(value.GetType().Name, CellText.Format(value), CellText.IsNumeric(value)), depth);
        }
    }

    /// <summary>Encodes a list, map or union.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Value.</param>
    /// <param name="depth">Current nesting.</param>
    /// <returns>Whether the value was written.</returns>
    private static bool WriteCollection(CellWriter writer, object value, int depth)
    {
        switch (value)
        {
            case AvroUnion union:
            {
                WriteUnion(writer, AvroKind, union.BranchIndex, union.Value, depth);
                return true;
            }

            case OrcUnion union:
            {
                WriteUnion(writer, OrcKind, union.Tag, union.Value, depth);
                return true;
            }

            case Variant { Value: { } leaf } when Codes.ContainsKey(leaf.GetType()):
            {
                WriteUnion(writer, VariantKind, 0, leaf, depth);
                return true;
            }

            case IEnumerable<KeyValuePair<string, object?>> fields:
            {
                WriteEntries(writer, Fields, [.. fields], depth);
                return true;
            }

            case IEnumerable<KeyValuePair<object, object?>> map:
            {
                WriteEntries(writer, Map, [.. map], depth);
                return true;
            }

            case IDictionary dictionary:
            {
                WriteEntries(writer, Map, Entries(dictionary), depth);
                return true;
            }

            case Array { Rank: > 1 } array:
            {
                WriteList(writer, NestedArray.From(array), depth);
                return true;
            }

            case IReadOnlyList<object?> list:
            {
                WriteList(writer, list, depth);
                return true;
            }

            case IList list:
            {
                WriteList(writer, Copy(list), depth);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Encodes list elements.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="list">Elements.</param>
    /// <param name="depth">Nesting of the list.</param>
    private static void WriteList(CellWriter writer, IReadOnlyList<object?> list, int depth)
    {
        writer.Byte(List);
        writer.Unsigned((ulong)list.Count);
        for (var index = 0; index < list.Count; index++)
        {
            Write(writer, list[index], depth + 1);
        }
    }

    /// <summary>Encodes fields or map entries.</summary>
    /// <typeparam name="TKey">Key type.</typeparam>
    /// <param name="writer">Destination.</param>
    /// <param name="code">Kind of entries.</param>
    /// <param name="entries">Entries.</param>
    /// <param name="depth">Nesting of the map.</param>
    private static void WriteEntries<TKey>(CellWriter writer, byte code, KeyValuePair<TKey, object?>[] entries, int depth)
    {
        writer.Byte(code);
        writer.Unsigned((ulong)entries.Length);
        foreach (var (key, item) in entries)
        {
            Write(writer, key, depth + 1);
            Write(writer, item, depth + 1);
        }
    }

    /// <summary>Encodes a wrapped value.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="kind">Kind of wrapper.</param>
    /// <param name="branch">Selected member of a union.</param>
    /// <param name="value">Wrapped value.</param>
    /// <param name="depth">Nesting of the wrapper.</param>
    private static void WriteUnion(CellWriter writer, byte kind, int branch, object? value, int depth)
    {
        writer.Byte(Union);
        writer.Byte(kind);
        writer.Signed(branch);
        Write(writer, value, depth + 1);
    }

    /// <summary>Copies a list of values, such as the array types of a provider.</summary>
    /// <param name="list">Elements.</param>
    /// <returns>The elements as objects.</returns>
    private static object?[] Copy(IList list)
    {
        var items = new object?[list.Count];
        list.CopyTo(items, 0);
        return items;
    }

    /// <summary>Copies the entries of a provider dictionary.</summary>
    /// <param name="dictionary">Entries.</param>
    /// <returns>The entries as objects.</returns>
    private static KeyValuePair<object, object?>[] Entries(IDictionary dictionary)
    {
        var entries = new KeyValuePair<object, object?>[dictionary.Count];
        var index = 0;
        foreach (DictionaryEntry entry in dictionary)
        {
            entries[index] = new(entry.Key, entry.Value);
            index++;
        }

        return entries;
    }

    /// <summary>Decodes a value.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The value.</returns>
    private static object? ReadValue(ref CellReader reader)
    {
        var code = reader.Byte();
        return code switch
        {
            Null => null,
            List => Read(ref reader),
            Fields => ReadFields(ref reader),
            Map => ReadMap(ref reader),
            Union => ReadUnion(ref reader),
            _ => Formats[code - FirstFormat].Read(ref reader),
        };
    }

    /// <summary>Decodes named fields.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The fields in their original order.</returns>
    private static OrderedDictionary<string, object?> ReadFields(ref CellReader reader)
    {
        var count = reader.Length();
        var fields = new OrderedDictionary<string, object?>(count, StringComparer.Ordinal);
        for (var index = 0; index < count; index++)
        {
            var name = (string)ReadValue(ref reader)!;
            fields[name] = ReadValue(ref reader);
        }

        return fields;
    }

    /// <summary>Decodes map entries.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The entries in their original order.</returns>
    private static KeyValuePair<object, object?>[] ReadMap(ref CellReader reader)
    {
        var entries = new KeyValuePair<object, object?>[reader.Length()];
        for (var index = 0; index < entries.Length; index++)
        {
            var key = ReadValue(ref reader)!;
            entries[index] = new(key, ReadValue(ref reader));
        }

        return entries;
    }

    /// <summary>Decodes a wrapped value.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The union or variant.</returns>
    private static object ReadUnion(ref CellReader reader)
    {
        var kind = reader.Byte();
        var branch = (int)reader.Signed();
        var value = ReadValue(ref reader);
        return kind switch
        {
            AvroKind => new AvroUnion(branch, value),
            OrcKind => new OrcUnion((byte)branch, value),
            _ => Variant.Create(value),
        };
    }
}

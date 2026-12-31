// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Text;

namespace ReactiveDB;

/// <summary>Parquet writing for declared field trees, including nested groups.</summary>
public static partial class Parquet
{
    /// <summary>Repetition type of a REQUIRED schema element.</summary>
    private const int WriteRequired = 0;

    /// <summary>Repetition type of a REPEATED schema element.</summary>
    private const int WriteRepeated = 2;

    /// <summary>Name of the repeated MAP entry group.</summary>
    private const string WriteMapEntries = "key_value";

    /// <summary>Writes declared fields, including DECIMAL, TIME, TIMESTAMP, LIST, MAP and STRUCT columns.</summary>
    /// <param name="rows">Input rows keyed by top-level field name.</param>
    /// <param name="schema">Ordered, uniquely named top-level fields.</param>
    /// <param name="destination">Writable output stream, which remains open.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentException">Invalid stream, schema or values.</exception>
    /// <exception cref="ArgumentNullException">An argument or row is null.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteFieldsAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyList<ParquetField> schema,
        Stream destination,
        CancellationToken cancellationToken) =>
        WriteFieldsAsync(rows, schema, destination, ParquetCompression.Uncompressed, false, false, cancellationToken);

    /// <summary>Writes declared fields with a page codec, optional page checksums and optional string dictionaries.</summary>
    /// <param name="rows">Input rows keyed by top-level field name.</param>
    /// <param name="schema">Ordered, uniquely named top-level fields.</param>
    /// <param name="destination">Writable output stream, which remains open.</param>
    /// <param name="compression">Page codec.</param>
    /// <param name="writePageChecksums">Whether to emit page CRC32 checksums.</param>
    /// <param name="dictionaryEncoding">Whether repeated string leaves use dictionary encoding.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentException">Invalid stream, schema or values.</exception>
    /// <exception cref="ArgumentNullException">An argument or row is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Unknown codec.</exception>
    public static async ValueTask<long> WriteFieldsAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyList<ParquetField> schema,
        Stream destination,
        ParquetCompression compression,
        bool writePageChecksums,
        bool dictionaryEncoding,
        CancellationToken cancellationToken)
    {
        WriteValidate(rows, destination, compression);
        var fields = ParquetField.Distinct(schema);
        return await WritePlannedAsync(rows, fields, destination, (compression, writePageChecksums, dictionaryEncoding, null, 0), WriteDefaultBounds, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Plans levels and physical leaves for one field.</summary>
    /// <param name="field">Declared field.</param>
    /// <param name="parent">Parent schema path.</param>
    /// <param name="levels">Parent repetition depth, definition level when present, and whether the field is REQUIRED.</param>
    /// <param name="leaves">Leaves in schema preorder.</param>
    /// <returns>The planned node.</returns>
    private static WriteNode WritePlan(ParquetField field, string[] parent, (int Repetition, int Definition, bool Required) levels, List<WriteLeaf> leaves)
    {
        string[] path = [.. parent, field.Name];
        var first = leaves.Count;
        var (repetition, definition, _) = levels;
        var kind = field.Kind;
        var childPath = kind switch
        {
            ParquetFieldKind.List => [.. path, "list"],
            ParquetFieldKind.Map => [.. path, WriteMapEntries],
            _ => path,
        };

        var children = new WriteNode[field.Children.Length];
        for (var index = 0; index < children.Length; index++)
        {
            var child = field.Children[index];
            var required = child.IsRequired || (kind == ParquetFieldKind.Map && index == 0);
            var wrapped = kind == ParquetFieldKind.Struct ? 0 : 1;
            children[index] = WritePlan(child, childPath, (repetition + wrapped, definition + wrapped + (required ? 0 : 1), required), leaves);
        }

        if (children.Length == 0)
        {
            leaves.Add(new(field, path, repetition, definition));
        }

        return new(field, levels, repetition + 1, (first, leaves.Count), children);
    }

    /// <summary>Shreds one value into repetition levels, definition levels and physical leaf values.</summary>
    /// <param name="node">Planned field.</param>
    /// <param name="value">Value, or null.</param>
    /// <param name="repetition">Repetition level of the first entry.</param>
    /// <param name="leaves">Leaf buffers.</param>
    /// <exception cref="ArgumentException">The value does not match the field.</exception>
    private static void WriteShred(WriteNode node, object? value, int repetition, WriteLeaf[] leaves)
    {
        if (value is null)
        {
            if (node.Levels.Required)
            {
                throw new ArgumentException("A required field or map key cannot be null.", "row");
            }

            WriteAbsent(node, repetition, node.Levels.Definition - 1, leaves);
            return;
        }

        switch (node.Field.Kind)
        {
            case ParquetFieldKind.List:
            {
                WriteShredList(node, value, repetition, leaves);
                return;
            }

            case ParquetFieldKind.Map:
            {
                WriteShredMap(node, value, repetition, leaves);
                return;
            }

            case ParquetFieldKind.Struct:
            {
                var fields = value as IReadOnlyDictionary<string, object?> ?? throw WriteMismatch();
                foreach (var child in node.Children)
                {
                    _ = fields.TryGetValue(child.Field.Name, out var item);
                    WriteShred(child, item, repetition, leaves);
                }

                return;
            }

            default:
            {
                var leaf = leaves[node.Leaves.First];
                leaf.Add(repetition, node.Levels.Definition, WriteLeafValue(leaf, value));
                return;
            }
        }
    }

    /// <summary>Shreds the elements of one present list.</summary>
    /// <param name="node">LIST node.</param>
    /// <param name="value">Enumerable list value.</param>
    /// <param name="repetition">Repetition level of the first element.</param>
    /// <param name="leaves">Leaf buffers.</param>
    /// <exception cref="ArgumentException">The value is not enumerable or an element does not match.</exception>
    private static void WriteShredList(WriteNode node, object value, int repetition, WriteLeaf[] leaves)
    {
        var count = 0;
        foreach (var item in value as IEnumerable ?? throw WriteMismatch())
        {
            WriteShred(node.Children[0], item, count == 0 ? repetition : node.Repetition, leaves);
            count++;
        }

        WriteEmpty(node, repetition, count, leaves);
    }

    /// <summary>Shreds the entries of one present map.</summary>
    /// <param name="node">MAP node.</param>
    /// <param name="value">Map value.</param>
    /// <param name="repetition">Repetition level of the first entry.</param>
    /// <param name="leaves">Leaf buffers.</param>
    /// <exception cref="ArgumentException">The value is not a map, a key is null or an entry does not match.</exception>
    private static void WriteShredMap(WriteNode node, object value, int repetition, WriteLeaf[] leaves)
    {
        var entries = WriteEntries(value);
        for (var index = 0; index < entries.Count; index++)
        {
            var level = index == 0 ? repetition : node.Repetition;
            WriteShred(node.Children[0], entries[index].Key, level, leaves);
            WriteShred(node.Children[1], entries[index].Value, level, leaves);
        }

        WriteEmpty(node, repetition, entries.Count, leaves);
    }

    /// <summary>Records an empty collection as a present group without entries.</summary>
    /// <param name="node">Collection node.</param>
    /// <param name="repetition">Repetition level.</param>
    /// <param name="count">Number of entries written.</param>
    /// <param name="leaves">Leaf buffers.</param>
    private static void WriteEmpty(WriteNode node, int repetition, int count, WriteLeaf[] leaves)
    {
        if (count == 0)
        {
            WriteAbsent(node, repetition, node.Levels.Definition, leaves);
        }
    }

    /// <summary>Records one absent entry for every leaf beneath a node.</summary>
    /// <param name="node">Absent or empty node.</param>
    /// <param name="repetition">Repetition level.</param>
    /// <param name="definition">Deepest defined level.</param>
    /// <param name="leaves">Leaf buffers.</param>
    private static void WriteAbsent(WriteNode node, int repetition, int definition, WriteLeaf[] leaves)
    {
        for (var index = node.Leaves.First; index < node.Leaves.End; index++)
        {
            leaves[index].Add(repetition, definition, null);
        }
    }

    /// <summary>Reads map entries from an ordered SQL map or a dictionary.</summary>
    /// <param name="value">Map value.</param>
    /// <returns>Entries in enumeration order.</returns>
    /// <exception cref="ArgumentException">The value is not a map.</exception>
    private static List<KeyValuePair<object?, object?>> WriteEntries(object value)
    {
        var entries = new List<KeyValuePair<object?, object?>>();
        if (value is IEnumerable<KeyValuePair<object, object?>> pairs)
        {
            foreach (var pair in pairs)
            {
                entries.Add(new(pair.Key, pair.Value));
            }

            return entries;
        }

        foreach (DictionaryEntry entry in value as IDictionary ?? throw WriteMismatch())
        {
            entries.Add(new(entry.Key, entry.Value));
        }

        return entries;
    }

    /// <summary>Creates the value mismatch error.</summary>
    /// <returns>The exception.</returns>
    private static ArgumentException WriteMismatch() => new("Value does not match schema.", "row");

    /// <summary>Writes the optional identifier after converted type attributes and before the logical annotation.</summary>
    /// <param name="element">Schema element in compact field order.</param>
    /// <param name="id">Identifier supplied by the caller.</param>
    private static void WriteFieldId(WriteCompact element, int? id)
    {
        if (id.HasValue)
        {
            element.Int(WriteValue9, id.Value);
        }
    }

    /// <summary>Emits the schema elements of one planned field in preorder.</summary>
    /// <param name="node">Planned field.</param>
    /// <param name="elements">Schema elements.</param>
    private static void WriteElements(WriteNode node, List<byte[]> elements)
    {
        var field = node.Field;
        var element = new WriteCompact();
        if (node.Children.Length == 0)
        {
            WriteLeafElement(field, element, node.Levels.Required);
            elements.Add(element.Finish());
            return;
        }

        var kind = field.Kind;
        var collection = kind is ParquetFieldKind.List or ParquetFieldKind.Map;
        element.Int(WriteValue3, node.Levels.Required ? WriteRequired : 1);
        element.Binary(WriteValue4, field.Name);
        element.Int(WriteValue5, collection ? 1 : node.Children.Length);
        if (collection)
        {
            var list = kind == ParquetFieldKind.List;
            element.Int(WriteValue6, list ? WriteValue3 : 1);
            var logical = new WriteCompact();
            logical.Struct(list ? WriteValue3 : WriteValue2, [0]);
            WriteFieldId(element, field.FieldId);
            element.Struct(Logical10, logical.Finish());
            elements.Add(element.Finish());
            var repeated = new WriteCompact();
            repeated.Int(WriteValue3, WriteRepeated);
            repeated.Binary(WriteValue4, list ? "list" : WriteMapEntries);
            repeated.Int(WriteValue5, node.Children.Length);
            elements.Add(repeated.Finish());
        }
        else
        {
            WriteFieldId(element, field.FieldId);
            elements.Add(element.Finish());
        }

        foreach (var child in node.Children)
        {
            WriteElements(child, elements);
        }
    }

    /// <summary>One physical column and its buffered levels and values for the current row group.</summary>
    /// <param name="column">Leaf field.</param>
    /// <param name="path">Schema path.</param>
    /// <param name="repetition">Maximum repetition level.</param>
    /// <param name="definition">Maximum definition level.</param>
    private sealed class WriteLeaf(ParquetField column, string[] path, int repetition, int definition)
    {
        /// <summary>Gets the leaf field.</summary>
        internal ParquetField Field => column;

        /// <summary>Gets the schema path.</summary>
        internal string[] Path => path;

        /// <summary>Gets the column name in messages.</summary>
        internal string Name => string.Join('.', path);

        /// <summary>Gets the maximum repetition level.</summary>
        internal int MaxRepetition => repetition;

        /// <summary>Gets the maximum definition level.</summary>
        internal int MaxDefinition => definition;

        /// <summary>Gets the physical type identifier, name and fixed width.</summary>
        internal (int Id, string Name, int Width) Physical { get; } = WritePhysical(column);

        /// <summary>Gets the buffered repetition levels.</summary>
        internal List<uint> Repetitions { get; } = [];

        /// <summary>Gets the buffered definition levels.</summary>
        internal List<uint> Definitions { get; } = [];

        /// <summary>Gets the buffered nonnull physical values.</summary>
        internal List<object> Values { get; } = [];

        /// <summary>Gets the PLAIN bytes of the buffered values. A Boolean counts as one byte.</summary>
        internal long ValueBytes { get; private set; }

        /// <summary>Gets the estimated encoded size, which is never below the real size of the levels and values.</summary>
        internal long Size => ValueBytes + ((long)Definitions.Count * WriteEntryBytes);

        /// <summary>Determines whether an entry has a value.</summary>
        /// <param name="entry">Entry index.</param>
        /// <returns>Whether the entry is not null.</returns>
        internal bool IsPresent(int entry) => Definitions[entry] == (uint)definition;

        /// <summary>Measures one physical value.</summary>
        /// <param name="value">Nonnull value.</param>
        /// <returns>PLAIN bytes, or at least the character count of a text that is too long for any page.</returns>
        internal long Measure(object value) => value switch
        {
            string text => sizeof(int) + (long)(text.Length > ParquetCrypto.MaximumModuleBytes ? text.Length : Encoding.UTF8.GetByteCount(text)),
            byte[] bytes => (Physical.Id == WriteValue6 ? sizeof(int) : 0) + (long)bytes.Length,
            int or float => sizeof(int),
            bool => 1,
            _ => sizeof(long),
        };

        /// <summary>Removes the last buffered row.</summary>
        /// <returns>Its entries in order.</returns>
        internal List<(int Repetition, int Definition, object? Value)> TakeRow()
        {
            var start = Repetitions.LastIndexOf(0);
            var value = Values.Count;
            var row = new List<(int Repetition, int Definition, object? Value)>(Definitions.Count - start);
            for (var entry = Definitions.Count - 1; entry >= start; entry--)
            {
                object? item = null;
                if (IsPresent(entry))
                {
                    value--;
                    item = Values[value];
                    ValueBytes -= Measure(item);
                }

                row.Add(((int)Repetitions[entry], (int)Definitions[entry], item));
            }

            row.Reverse();
            Repetitions.RemoveRange(start, row.Count);
            Definitions.RemoveRange(start, row.Count);
            Values.RemoveRange(value, Values.Count - value);
            return row;
        }

        /// <summary>Buffers one level pair and an optional value.</summary>
        /// <param name="level">Repetition level.</param>
        /// <param name="defined">Definition level.</param>
        /// <param name="value">Physical value, or null.</param>
        internal void Add(int level, int defined, object? value)
        {
            Repetitions.Add((uint)level);
            Definitions.Add((uint)defined);
            if (value is null)
            {
                return;
            }

            Values.Add(value);
            ValueBytes += Measure(value);
        }

        /// <summary>Clears buffered entries after a row group is written.</summary>
        internal void Clear()
        {
            Repetitions.Clear();
            Definitions.Clear();
            Values.Clear();
            ValueBytes = 0;
        }
    }

    /// <summary>A planned field with its levels and leaf interval.</summary>
    /// <param name="Field">Declared field.</param>
    /// <param name="Levels">Parent repetition depth, definition level when present, and whether the field is REQUIRED.</param>
    /// <param name="Repetition">Repetition level of second and later LIST or MAP entries.</param>
    /// <param name="Leaves">First leaf and exclusive end leaf.</param>
    /// <param name="Children">Planned children.</param>
    private sealed record WriteNode(ParquetField Field, (int Repetition, int Definition, bool Required) Levels, int Repetition, (int First, int End) Leaves, WriteNode[] Children);
}

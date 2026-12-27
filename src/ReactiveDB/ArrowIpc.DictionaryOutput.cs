// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Incremental dictionary emission for Arrow IPC.</summary>
public static partial class ArrowIpc
{
    /// <summary>Resolves selected columns before writing the first byte.</summary>
    /// <param name="columns">Output schema.</param>
    /// <param name="encoding">Optional dictionary policy.</param>
    /// <returns>Per-column encoders for this export only.</returns>
    /// <exception cref="ArgumentException">A selected column is absent.</exception>
    private static DictionaryColumn?[]? BindDictionaries(KeyValuePair<string, Type>[] columns, ArrowDictionaryEncoding? encoding)
    {
        if (encoding is null)
        {
            return null;
        }

        var names = new HashSet<string>(encoding.Columns, StringComparer.Ordinal);
        var result = new DictionaryColumn?[columns.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            if (!names.Remove(columns[index].Key))
            {
                continue;
            }

            result[index] = new(encoding.MaxEntriesPerColumn, encoding.IndexWidth);
        }

        if (names.Count != 0)
        {
            throw new ArgumentException("Every selected dictionary column must exist in the output schema.", nameof(encoding));
        }

        return result;
    }

    /// <summary>Writes dictionary definitions with stable column ordinals as identifiers.</summary>
    /// <param name="fields">Schema fields in output order.</param>
    /// <param name="dictionaries">Bound dictionaries.</param>
    private static void SetDictionaryTypes(SortedDictionary<int, object>[] fields, DictionaryColumn?[]? dictionaries)
    {
        if (dictionaries is null)
        {
            return;
        }

        for (var index = 0; index < dictionaries.Length; index++)
        {
            if (dictionaries[index] is not { } column)
            {
                continue;
            }

            var integer = new SortedDictionary<int, object> { [IntBitWidthField] = column.IndexWidth * BitsPerByte, [IntSignedField] = true };
            fields[index][FieldDictionaryField] = new SortedDictionary<int, object> { [0] = (long)index, [1] = integer };
        }
    }

    /// <summary>Emits new dictionary entries before the first batch referring to them.</summary>
    private sealed partial class WriteOutput
    {
        /// <summary>Empty dictionary maps shared by exports without field descriptors.</summary>
        private static readonly NestedDictionaryState EmptyNestedDictionaries = new([], []);

        /// <summary>Explicit dictionary descriptors and indices owned by this export.</summary>
        private readonly NestedDictionaryState _nestedDictionaryState = BindNestedDictionaries(descriptors);

        /// <summary>Offset, metadata and body sizes of dictionary messages for file output.</summary>
        private List<long>? _dictionaryBlocks;

        /// <summary>Binds explicit dictionaries once, without allocating on the plain path.</summary>
        /// <param name="fields">Optional logical output fields.</param>
        /// <returns>Descriptors in dependency order and their bounded encoders.</returns>
        private static NestedDictionaryState BindNestedDictionaries(ArrowIpcField[]? fields)
        {
            if (fields is null)
            {
                return EmptyNestedDictionaries;
            }

            var descriptors = BindNestedDictionaryFields(fields);
            return new(descriptors, BindNestedDictionaryColumns(descriptors));
        }

        /// <summary>Collects dictionaries after their child dependencies.</summary>
        /// <param name="fields">Logical output fields.</param>
        /// <returns>Unique dictionaries in dependency order.</returns>
        private static Dictionary<long, ArrowIpcField> BindNestedDictionaryFields(ArrowIpcField[] fields)
        {
            var result = new Dictionary<long, ArrowIpcField>();
            foreach (var field in fields)
            {
                Add(field);
            }

            return result;

            void Add(in ArrowIpcField field)
            {
                foreach (var child in field.Nested?.Children ?? [])
                {
                    Add(child);
                }

                if (field.DictionaryId is long id && !result.TryAdd(id, field))
                {
                    throw new ArgumentException("Each output dictionary must have a unique identifier.", nameof(fields));
                }
            }
        }

        /// <summary>Allocates bounded explicit dictionary encoders.</summary>
        /// <param name="fields">Bound explicit dictionary fields.</param>
        /// <returns>Encoders keyed by dictionary identifier.</returns>
        private static Dictionary<long, DictionaryColumn> BindNestedDictionaryColumns(Dictionary<long, ArrowIpcField> fields)
        {
            var result = new Dictionary<long, DictionaryColumn>();
            foreach (var (id, field) in fields)
            {
                var limit = field.IndexWidth switch
                {
                    sizeof(sbyte) => sbyte.MaxValue + 1,
                    sizeof(short) => short.MaxValue + 1,
                    _ => MaximumBatchRows,
                };
                result.Add(id, new(limit, field.IndexWidth));
            }

            return result;
        }

        /// <summary>Enumerates the nearest encoded descendants of a dictionary value.</summary>
        /// <param name="field">Logical dictionary value layout.</param>
        /// <returns>Identifiers of immediate dictionary dependencies.</returns>
        private static IEnumerable<long> DictionaryDependencies(ArrowIpcField field)
        {
            foreach (var child in field.Nested?.Children ?? [])
            {
                if (child.DictionaryId is long id)
                {
                    yield return id;
                }
                else
                {
                    foreach (var descendant in DictionaryDependencies(child))
                    {
                        yield return descendant;
                    }
                }
            }
        }

        /// <summary>Writes a physical column or its dictionary indices.</summary>
        /// <param name="index">Field ordinal.</param>
        /// <param name="values">Visible values.</param>
        /// <param name="body">Record body.</param>
        /// <param name="buffers">Record buffers.</param>
        /// <returns>Number of null indices or values.</returns>
        private long AppendColumn(int index, ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers) =>
            _dictionaries?[index] is { } dictionary
                ? dictionary.Append(values, body, buffers)
                : WriteColumn(values, columns[index].Value, body, buffers, descriptors is null ? default : descriptors[index]);

        /// <summary>Emits initial dictionaries, including empty bases, and later nonempty deltas.</summary>
        /// <param name="encoder">Reusable Zstandard context.</param>
        /// <param name="packed">Reusable compression buffer.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask WriteDictionaries(ZstdSharp.Compressor? encoder, MemoryStream? packed)
        {
            foreach (var id in _nestedDictionaryState.Fields.Keys)
            {
                await WriteNestedDictionary(id, encoder, packed);
            }

            for (var index = 0; index < (_dictionaries?.Length ?? 0); index++)
            {
                if (_dictionaries![index] is not { } dictionary || (dictionary.Emitted && dictionary.Pending.Count == 0))
                {
                    continue;
                }

                cancellationToken.ThrowIfCancellationRequested();
                await using var body = new MemoryStream();
                var buffers = new List<long>();
                var count = dictionary.Pending.Count;
                var field = descriptors is null ? default : descriptors[index] with { DictionaryId = null };
                var nodes = new long[field.NodeCount * PairWords];
                WriteDictionaryValues(index, CollectionsMarshal.AsSpan(dictionary.Pending), field, body, buffers, nodes);

                // Top-level encoding uses scalar or recursively plain export descriptors, so it has no nested dictionaries.
                await WriteBody(count, body, nodes, buffers, encoder, packed, (index, dictionary.Emitted));
                dictionary.Emitted = true;
                dictionary.Pending.Clear();
            }
        }

        /// <summary>Encodes pending values using their logical layout.</summary>
        /// <param name="index">Top-level column ordinal.</param>
        /// <param name="values">Pending entries.</param>
        /// <param name="field">Logical layout.</param>
        /// <param name="body">Message body.</param>
        /// <param name="buffers">Buffer descriptors.</param>
        /// <param name="nodes">Field nodes.</param>
        private void WriteDictionaryValues(int index, ReadOnlySpan<object?> values, in ArrowIpcField field, MemoryStream body, List<long> buffers, long[] nodes)
        {
            if (field.Name is null)
            {
                nodes[0] = values.Length;
                nodes[1] = WriteColumn(values, columns[index].Value, body, buffers, field);
                return;
            }

            var node = 0;
            WriteNestedChild(values, field, body, buffers, nodes, ref node, _nestedDictionaryState.Columns);
        }

        /// <summary>Writes a dictionary after preparing and emitting its nested dependencies.</summary>
        /// <param name="id">Dictionary identifier.</param>
        /// <param name="encoder">Optional compression context.</param>
        /// <param name="packed">Reusable compression buffer.</param>
        /// <returns>Write completion.</returns>
        private async ValueTask WriteNestedDictionary(long id, ZstdSharp.Compressor? encoder, MemoryStream? packed)
        {
            var dictionary = _nestedDictionaryState.Columns[id];
            if (dictionary.Emitted && dictionary.Pending.Count == 0)
            {
                return;
            }

            var field = _nestedDictionaryState.Fields[id] with { DictionaryId = null };
            var count = dictionary.Pending.Count;
            await using var body = new MemoryStream();
            var buffers = new List<long>();
            var nodes = new long[field.NodeCount * PairWords];
            var node = 0;
            WriteNestedChild(CollectionsMarshal.AsSpan(dictionary.Pending), field, body, buffers, nodes, ref node, _nestedDictionaryState.Columns);
            foreach (var child in DictionaryDependencies(field))
            {
                await WriteNestedDictionary(child, encoder, packed);
            }

            await WriteBody(count, body, nodes, buffers, encoder, packed, (id, dictionary.Emitted));
            dictionary.Emitted = true;
            dictionary.Pending.Clear();
        }

        /// <summary>Holds dictionary descriptors and their export-local encoders.</summary>
        /// <param name="Fields">Descriptors in dependency order.</param>
        /// <param name="Columns">Bound encoders keyed by dictionary identifier.</param>
        private readonly record struct NestedDictionaryState(Dictionary<long, ArrowIpcField> Fields, Dictionary<long, DictionaryColumn> Columns);
    }
}

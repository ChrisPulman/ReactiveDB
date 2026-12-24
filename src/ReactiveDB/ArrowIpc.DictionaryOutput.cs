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
    /// <param name="fields">Optional field descriptors.</param>
    /// <returns>Per-column encoders for this export only.</returns>
    /// <exception cref="ArgumentException">A selected column is absent.</exception>
    /// <exception cref="NotSupportedException">A nested field was selected for dictionary encoding.</exception>
    private static DictionaryColumn?[]? BindDictionaries(KeyValuePair<string, Type>[] columns, ArrowDictionaryEncoding? encoding, ArrowIpcField[]? fields)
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

            if (fields?[index].Nested is not null)
            {
                throw new NotSupportedException("Dictionary encoding is unavailable for nested fields.");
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
        /// <summary>Offset, metadata and body sizes of dictionary messages for file output.</summary>
        private List<long>? _dictionaryBlocks;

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
            for (var index = 0; index < _dictionaries!.Length; index++)
            {
                if (_dictionaries[index] is not { } dictionary || (dictionary.Emitted && dictionary.Pending.Count == 0))
                {
                    continue;
                }

                cancellationToken.ThrowIfCancellationRequested();
                await using var body = new MemoryStream();
                var buffers = new List<long>();
                var count = dictionary.Pending.Count;
                var field = descriptors is null ? default : descriptors[index];
                _ = WriteColumn(CollectionsMarshal.AsSpan(dictionary.Pending), columns[index].Value, body, buffers, field);
                await WriteBody(count, body, [count, 0], buffers, encoder, packed, (index, dictionary.Emitted));
                dictionary.Emitted = true;
                dictionary.Pending.Clear();
            }
        }
    }
}

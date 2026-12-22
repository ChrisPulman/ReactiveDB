// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Materializes nullable ORC columns in schema order.</summary>
public static partial class OrcFile
{
    /// <summary>Decodes the schema graph for a single stripe.</summary>
    /// <param name="types">Type directory.</param>
    /// <param name="columns">Per-column payloads.</param>
    /// <param name="token">Cancellation signal.</param>
    private sealed class StripeDecoder(IReadOnlyList<OrcType> types, ColumnStreams[] columns, CancellationToken token)
    {
        /// <summary>Maximum nesting depth.</summary>
        private const int MaxDepth = 64;

        /// <summary>Maximum number of values expanded per stripe.</summary>
        private const int CellLimit = 16 * MaxValues;

        /// <summary>Remaining decoding capacity.</summary>
        private int _remaining = CellLimit;

        /// <summary>Decodes child columns once per structure.</summary>
        /// <param name="type">Structure schema.</param>
        /// <param name="count">Non-null structure count.</param>
        /// <param name="depth">Parent nesting depth.</param>
        /// <returns>Decoded columns in schema order.</returns>
        /// <exception cref="FormatException">Duplicate names.</exception>
        internal object?[][] Fields(OrcType type, int count, int depth)
        {
            var fields = new object?[type.Children.Count][];
            var names = new HashSet<string>(fields.Length, StringComparer.Ordinal);
            for (var field = 0; field < fields.Length; field++)
            {
                if (!names.Add(type.FieldNames[field]))
                {
                    throw new FormatException("Duplicate ORC field name.");
                }

                fields[field] = Column((int)type.Children[field], count, depth + 1);
            }

            return fields;
        }

        /// <summary>Materializes a single requested row.</summary>
        /// <param name="type">Structure schema.</param>
        /// <param name="fields">Decoded columns.</param>
        /// <param name="index">Row offset.</param>
        /// <returns>An independent row dictionary.</returns>
        internal Dictionary<string, object?> Row(OrcType type, object?[][] fields, int index)
        {
            token.ThrowIfCancellationRequested();
            var row = new Dictionary<string, object?>(fields.Length, StringComparer.Ordinal);
            for (var field = 0; field < fields.Length; field++)
            {
                row.Add(type.FieldNames[field], fields[field][index]);
            }

            return row;
        }

        /// <summary>Builds nested structure values.</summary>
        /// <param name="type">Structure schema.</param>
        /// <param name="count">Non-null structure count.</param>
        /// <param name="depth">Parent nesting depth.</param>
        /// <returns>Decoded rows.</returns>
        private object?[] Structure(OrcType type, int count, int depth)
        {
            var fields = Fields(type, count, depth);
            var rows = new object?[count];
            for (var index = 0; index < count; index++)
            {
                rows[index] = Row(type, fields, index);
            }

            return rows;
        }

        /// <summary>Expands present bits into nullable values.</summary>
        /// <param name="id">Type identifier.</param>
        /// <param name="count">Logical row count.</param>
        /// <param name="depth">Nesting depth.</param>
        /// <returns>Column values.</returns>
        /// <exception cref="FormatException">The column exceeds resource limits.</exception>
        private object?[] Column(int id, int count, int depth)
        {
            token.ThrowIfCancellationRequested();
            _remaining -= Math.Max(count, 1);
            if (Math.Min(_remaining, MaxDepth - depth) < 0)
            {
                throw new FormatException("ORC stripe expansion exceeds the supported limits.");
            }

            var streams = columns[id];
            if (!streams.Streams.TryGetValue(0, out var bitmap))
            {
                return ValuesFor(types[id], streams, count, depth);
            }

            var present = DecodeBits(bitmap.Span, count, token);
            var actual = present.AsSpan().Count(true);
            var decoded = ValuesFor(types[id], streams, actual, depth);
            var result = new object?[count];
            var index = 0;
            for (var row = 0; row < count; row++)
            {
                if (!present[row])
                {
                    continue;
                }

                result[row] = decoded[index];
                index++;
            }

            return result;
        }

        /// <summary>Dispatches non-null values by type.</summary>
        /// <param name="type">Column schema.</param>
        /// <param name="streams">Column payloads.</param>
        /// <param name="count">Value count.</param>
        /// <param name="depth">Nesting depth.</param>
        /// <returns>Decoded values.</returns>
        private object?[] ValuesFor(OrcType type, ColumnStreams streams, int count, int depth)
        {
            const int doubleKind = 6;
            const int timestamp = 9;
            const int union = 13;
            const int decimalKind = 14;
            const int date = 15;
            return type.Kind switch
            {
                <= doubleKind or date => NumericValues(type.Kind, streams.Get(1), count, streams.V2, token),
                timestamp or MaximumKind => TimestampValues(type.Kind, streams, count, token),
                decimalKind => DecimalValues(streams, count, token),
                StructKind => Structure(type, count, depth),
                ListKind or MapKind => Collections(type, streams, count, depth),
                union => Unions(type, streams, count, depth),
                _ => TextValues(type.Kind, streams, count, token),
            };
        }

        /// <summary>Scatters compact child values by the unsigned tag stream.</summary>
        /// <param name="type">Union schema.</param>
        /// <param name="streams">Column payloads.</param>
        /// <param name="count">Non-null unions.</param>
        /// <param name="depth">Nesting depth.</param>
        /// <returns>Tagged values.</returns>
        /// <exception cref="FormatException">The union shape or a tag is invalid.</exception>
        private object?[] Unions(OrcType type, ColumnStreams streams, int count, int depth)
        {
            const int maxVariants = 256;
            if (type.Children.Count is 0 or > maxVariants)
            {
                throw new FormatException("Invalid ORC union size.");
            }

            var tags = DecodeBytes(streams.Get(1), count, token);
            var sizes = new int[type.Children.Count];
            foreach (var tag in tags)
            {
                if (tag >= sizes.Length)
                {
                    throw new FormatException("Unknown ORC union tag.");
                }

                sizes[tag]++;
            }

            var variants = new object?[sizes.Length][];
            for (var tag = 0; tag < sizes.Length; tag++)
            {
                variants[tag] = Column((int)type.Children[tag], sizes[tag], depth + 1);
                sizes[tag] = 0;
            }

            var result = new object?[count];
            for (var row = 0; row < count; row++)
            {
                token.ThrowIfCancellationRequested();
                var tag = tags[row];
                result[row] = new OrcUnion(tag, variants[tag][sizes[tag]]);
                sizes[tag]++;
            }

            return result;
        }

        /// <summary>Splits flattened child columns into lists and maps.</summary>
        /// <param name="type">Collection schema.</param>
        /// <param name="streams">Column payloads.</param>
        /// <param name="count">Collection count.</param>
        /// <param name="depth">Nesting depth.</param>
        /// <returns>Collection values.</returns>
        /// <exception cref="FormatException">Invalid collection length.</exception>
        private object?[] Collections(OrcType type, ColumnStreams streams, int count, int depth)
        {
            var lengths = Integers(streams.Get(SecondField), count, false, streams.V2, token);
            var total = 0;
            foreach (var length in lengths)
            {
                if ((ulong)length > (ulong)(MaxValues - total))
                {
                    throw new FormatException("Invalid ORC collection length.");
                }

                total += (int)length;
            }

            var items = Column((int)type.Children[0], total, depth + 1);
            var values = type.Kind == MapKind ? Column((int)type.Children[1], total, depth + 1) : null;
            var result = new object?[count];
            var start = 0;
            for (var row = 0; row < count; row++)
            {
                token.ThrowIfCancellationRequested();
                var size = (int)lengths[row];
                result[row] = values is null ? items.AsSpan(start, size).ToArray() : Map(items, values, start, size);
                start += size;
            }

            return result;
        }

        /// <summary>Builds a map from parallel key and value columns.</summary>
        /// <param name="keys">Non-null keys.</param>
        /// <param name="values">Corresponding values.</param>
        /// <param name="start">First item.</param>
        /// <param name="size">Map length.</param>
        /// <returns>Decoded map.</returns>
        /// <exception cref="FormatException">A key is null or duplicated.</exception>
        private Dictionary<object, object?> Map(object?[] keys, object?[] values, int start, int size)
        {
            var result = new Dictionary<object, object?>(size);
            for (var index = start; index < start + size; index++)
            {
                token.ThrowIfCancellationRequested();
                if (keys[index] is not { } key || !result.TryAdd(key, values[index]))
                {
                    throw new FormatException("Null or duplicate ORC map key.");
                }
            }

            return result;
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Recursive Arrow record batch decoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Reads field nodes and buffers in depth-first schema order.</summary>
    /// <param name="batch">The record batch metadata.</param>
    /// <param name="nodes">The first field node position.</param>
    /// <param name="buffers">The decoded buffer source.</param>
    /// <param name="dictionaries">Available dictionary values.</param>
    /// <param name="ordinal">The record batch ordinal.</param>
    /// <param name="budget">The cumulative decoding allowance.</param>
    /// <param name="counts">Validated variadic count vector.</param>
    private ref struct BatchReader(ArrowFlatTable batch, int nodes, BatchBuffers buffers, Dictionary<long, List<object?>>? dictionaries, long ordinal, ReadBudget budget, int counts)
    {
        /// <summary>The mutable buffer decoding state.</summary>
        private BatchBuffers _buffers = buffers;

        /// <summary>The next field node ordinal.</summary>
        private int _node;

        /// <summary>The next body buffer ordinal.</summary>
        private int _buffer;

        /// <summary>Maximum logical view payload across all columns of this batch.</summary>
        private long _viewBytes = MaximumBodyBytes;

        /// <summary>Allowance for copies of mutable run payloads in this batch.</summary>
        private long _runBytes = MaximumBodyBytes;

        /// <summary>The next variadic buffer count ordinal.</summary>
        private int _variadic;

        /// <summary>Gets whether dictionary value children retain their indices until a record batch uses them.</summary>
        internal bool DeferDictionaries { private get; init; }

        /// <summary>Reads a field and all of its descendants.</summary>
        /// <param name="field">The logical field.</param>
        /// <param name="rows">The required field length.</param>
        /// <returns>Owned field values.</returns>
        /// <exception cref="FormatException">A field node or buffer is invalid.</exception>
        internal object?[] Read(in ArrowIpcField field, int rows)
        {
            var position = nodes + (_node * StructSize);
            _node++;
            var nullCount = batch.ReadInlineInt64(position + SecondMember);
            ValidateFieldNode(batch.ReadInlineInt64(position), rows, nullCount, field);
            if (field.DictionaryId.HasValue)
            {
                var bitmap = ReadValidity(ReadNextBuffer(), rows, nullCount, field.Name);
                return ReadIndices(bitmap, ReadNextBuffer(), rows, field, (dictionaries, DeferDictionaries), ordinal, ref _runBytes);
            }

            if (field.IsNullType)
            {
                return ReadNulls(rows, nullCount, field.Name);
            }

            if (field.Nested is { Kind: RunEndType } runs)
            {
                return ReadRuns(runs, rows, nullCount);
            }

            if (field.Nested is { Kind: UnionType } union)
            {
                return ReadUnion(union, rows, nullCount);
            }

            var validity = ReadValidity(ReadNextBuffer(), rows, nullCount, field.Name);
            if (field.Nested is { } layout)
            {
                return ReadNested(layout, rows, validity);
            }

            var data = ReadNextBuffer();
            if (field.IsView)
            {
                var count = (int)batch.ReadInlineInt64(counts + (_variadic * sizeof(long)));
                _variadic++;
                var payloads = new ReadOnlyMemory<byte>[count];
                for (var index = 0; index < count; index++)
                {
                    payloads[index] = ReadNextBuffer();
                }

                return ReadViewValues(validity, data, payloads, rows, field, ref _viewBytes);
            }

            return field.ByteWidth switch
            {
                ArrowIpcField.BooleanWidth => ReadBooleans(validity, data, rows, field.Name),
                _ when field.FixedBinaryWidth is { } width => ReadFixedBinary(validity, data, rows, width, field.Name),
                ArrowIpcField.Utf8Width => ReadVariable(validity, data, ReadNextBuffer(), rows, field.Name, field.LargeOffsets, true),
                ArrowIpcField.BinaryWidth => ReadVariable(validity, data, ReadNextBuffer(), rows, field.Name, field.LargeOffsets, false),
                _ => ReadFixedValues(validity, data, rows, field),
            };
        }

        /// <summary>Reads union tags and checked child selections.</summary>
        /// <param name="layout">Union schema.</param>
        /// <param name="rows">Logical row count.</param>
        /// <param name="nullCount">Parent null count, which must be zero.</param>
        /// <returns>Owned tagged child values.</returns>
        /// <exception cref="FormatException">A type code, offset, or child length is invalid.</exception>
        private object?[] ReadUnion(ArrowChildLayout layout, int rows, long nullCount)
        {
            var tags = ReadNextBuffer();
            var offsets = layout.Size == 1 ? ReadNextBuffer() : ReadOnlyMemory<byte>.Empty;
            ValidateUnionBuffers(layout.Size, rows, nullCount, tags.Length, offsets.Length);

            var children = new object?[layout.Children.Length][];
            for (var index = 0; index < children.Length; index++)
            {
                var count = ReadChildLength();
                if (layout.Size == 0 && count != rows)
                {
                    throw new FormatException("Arrow sparse union child length differs from its parent.");
                }

                budget.ConsumeRecords(count, 1, true);
                children[index] = Read(layout.Children[index], count);
            }

            return SelectUnionValues(layout, rows, tags, offsets, children, ref _runBytes);
        }

        /// <summary>Validates physical runs before reading their compact values.</summary>
        /// <param name="layout">Run-end and value fields.</param>
        /// <param name="rows">Logical count.</param>
        /// <param name="nullCount">Physical parent null count.</param>
        /// <returns>Expanded logical values.</returns>
        /// <exception cref="FormatException">Invalid run metadata.</exception>
        private object?[] ReadRuns(ArrowChildLayout layout, int rows, long nullCount)
        {
            var runs = ReadChildLength();
            if (nullCount != 0 || runs > rows)
            {
                throw new FormatException("Invalid Arrow run-end parent or run count.");
            }

            budget.ConsumeRecords(runs, RunEndChildCount, true);
            var position = nodes + (_node * StructSize);
            _node++;
            ref readonly var ends = ref layout.Children[RunEndColumn];
            var nulls = batch.ReadInlineInt64(position + SecondMember);
            ValidateFieldNode(runs, runs, nulls, ends);
            _ = ReadValidity(ReadNextBuffer(), runs, nulls, ends.Name);
            var data = ReadNextBuffer();
            ValidateRunEnds(data, ends.ByteWidth, runs, rows);
            var values = Read(layout.Children[RunValueColumn], runs);
            return ExpandRuns(data, ends.ByteWidth, values, rows, ref _runBytes);
        }

        /// <summary>Reads the parent buffers before recursively decoding children.</summary>
        /// <param name="layout">The nested physical layout.</param>
        /// <param name="rows">The parent length.</param>
        /// <param name="validity">The parent validity bitmap.</param>
        /// <returns>Owned list or struct values.</returns>
        /// <exception cref="FormatException">A child length is invalid.</exception>
        private object?[] ReadNested(ArrowChildLayout layout, int rows, ReadOnlyMemory<byte> validity)
        {
            if (layout.Kind is ListViewType or LargeListViewType)
            {
                return ReadListView(layout, rows, validity);
            }

            var offsets = layout.Kind is ListType or LargeListType or MapType ? ReadNextBuffer() : ReadOnlyMemory<byte>.Empty;
            if (layout.Kind != StructType)
            {
                var childRows = ReadChildLength();
                ValidateListOffsets(layout, rows, offsets, childRows);
                budget.ConsumeRecords(childRows, 1, true);
                if (layout.Kind == MapType)
                {
                    return ReadMap(layout.Children[0], childRows, rows, validity, offsets);
                }

                var child = Read(layout.Children[0], childRows);
                return ReadListValues(layout, rows, validity, offsets, child);
            }

            var children = new object?[layout.Children.Length][];
            for (var index = 0; index < children.Length; index++)
            {
                var childRows = ReadChildLength();
                if (childRows != rows)
                {
                    throw new FormatException("Arrow struct child length does not match its parent.");
                }

                budget.ConsumeRecords(childRows, 1, true);
                children[index] = Read(layout.Children[index], childRows);
            }

            return ReadStructValues(layout, rows, validity, children);
        }

        /// <summary>Validates a view's independent ranges before allocating children.</summary>
        /// <param name="layout">View descriptor.</param>
        /// <param name="rows">Parent row count.</param>
        /// <param name="validity">Validated parent bitmap.</param>
        /// <returns>Independent list values.</returns>
        private object?[] ReadListView(ArrowChildLayout layout, int rows, ReadOnlyMemory<byte> validity)
        {
            var large = layout.Kind == LargeListViewType;
            var offsets = ReadNextBuffer();
            var sizes = ReadNextBuffer();
            var childRows = ReadChildLength();
            var visible = ValidateViews(rows, large, offsets, sizes, childRows, validity);
            budget.ConsumeRecords(childRows, 1, true);
            budget.ConsumeRecords(visible, 1, true);
            var child = Read(layout.Children[0], childRows);
            return ReadViews(rows, large, offsets, sizes, child, validity);
        }

        /// <summary>Decodes map entries directly into ordered pairs without allocating per-entry dictionaries.</summary>
        /// <param name="entries">Entries struct.</param>
        /// <param name="count">Physical entry count.</param>
        /// <param name="rows">Map count.</param>
        /// <param name="validity">Map bitmap.</param>
        /// <param name="offsets">Validated map offsets.</param>
        /// <returns>One ordered array per present map.</returns>
        /// <exception cref="FormatException">A decoded map key is null.</exception>
        private object?[] ReadMap(in ArrowIpcField entries, int count, int rows, ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> offsets)
        {
            if (entries.DictionaryId.HasValue)
            {
                return ReadDictionaryMap(entries, count, rows, validity, offsets);
            }

            var position = nodes + (_node * StructSize);
            _node++;
            var nulls = batch.ReadInlineInt64(position + SecondMember);
            ValidateFieldNode(batch.ReadInlineInt64(position), count, nulls, entries);
            _ = ReadValidity(ReadNextBuffer(), count, nulls, entries.Name);
            budget.ConsumeRecords(count, MapEntryFieldCount, true);
            var fields = entries.Nested!.Children;
            var keys = Read(fields[MapKeyColumn], count);
            var values = Read(fields[MapValueColumn], count);
            var result = new object?[rows];
            for (var row = 0; row < rows; row++)
            {
                if (IsNull(validity.Span, row))
                {
                    continue;
                }

                var start = (int)ReadOffset(offsets.Span[(row * OffsetWidth)..], false);
                var end = (int)ReadOffset(offsets.Span[((row + 1) * OffsetWidth)..], false);
                var pairs = new KeyValuePair<object, object?>[end - start];
                for (var index = start; index < end; index++)
                {
                    pairs[index - start] = new(keys[index] ?? throw new FormatException("Arrow map keys cannot be null."), values[index]);
                }

                result[row] = pairs;
            }

            return result;
        }

        /// <summary>Materializes maps whose entry structs use dictionary indices.</summary>
        /// <param name="entries">Dictionary encoded entries descriptor.</param>
        /// <param name="count">Physical entry index count.</param>
        /// <param name="rows">Map count.</param>
        /// <param name="validity">Map bitmap.</param>
        /// <param name="offsets">Validated map offsets.</param>
        /// <returns>Owned ordered map entries.</returns>
        /// <exception cref="FormatException">A decoded entry or key is null.</exception>
        private object?[] ReadDictionaryMap(in ArrowIpcField entries, int count, int rows, ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> offsets)
        {
            var decoded = Read(entries, count);
            var fields = entries.Nested!.Children;
            var result = new object?[rows];
            for (var row = 0; row < rows; row++)
            {
                if (IsNull(validity.Span, row))
                {
                    continue;
                }

                var start = (int)ReadOffset(offsets.Span[(row * OffsetWidth)..], false);
                var end = (int)ReadOffset(offsets.Span[((row + 1) * OffsetWidth)..], false);
                if (DeferDictionaries)
                {
                    result[row] = new DictionaryMapEntries(decoded.AsSpan(start, end - start).ToArray(), fields[MapKeyColumn].Name, fields[MapValueColumn].Name);
                    continue;
                }

                var pairs = new KeyValuePair<object, object?>[end - start];
                for (var index = start; index < end; index++)
                {
                    if (decoded[index] is not Dictionary<string, object?> entry || entry[fields[MapKeyColumn].Name] is not { } key)
                    {
                        throw new FormatException("Arrow map entries and keys cannot be null.");
                    }

                    pairs[index - start] = new(key, entry[fields[MapValueColumn].Name]);
                }

                result[row] = pairs;
            }

            return result;
        }

        /// <summary>Consumes the next buffer in physical schema order.</summary>
        /// <returns>The decoded buffer bytes.</returns>
        private ReadOnlyMemory<byte> ReadNextBuffer()
        {
            var data = _buffers.Read(_buffer);
            _buffer++;
            return data;
        }

        /// <summary>Validates the next child length before allocating its values.</summary>
        /// <returns>The supported child row count.</returns>
        /// <exception cref="FormatException">The child length exceeds the supported range.</exception>
        private readonly int ReadChildLength()
        {
            var length = batch.ReadInlineInt64(nodes + (_node * StructSize));
            return length is >= 0 and <= MaximumBatchRows
                ? (int)length
                : throw new FormatException("Arrow nested child length exceeds the supported range.");
        }
    }
}

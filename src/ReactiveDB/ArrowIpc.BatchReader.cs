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
    private ref struct BatchReader(ArrowFlatTable batch, int nodes, BatchBuffers buffers, Dictionary<long, List<object?>>? dictionaries, long ordinal, ReadBudget budget)
    {
        /// <summary>The mutable buffer decoding state.</summary>
        private BatchBuffers _buffers = buffers;

        /// <summary>The next field node ordinal.</summary>
        private int _node;

        /// <summary>The next body buffer ordinal.</summary>
        private int _buffer;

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
            if (field.IsNullType && !field.DictionaryId.HasValue)
            {
                return ReadNulls(rows, nullCount, field.Name);
            }

            var validity = ReadValidity(ReadNextBuffer(), rows, nullCount, field.Name);
            if (field.Nested is { } layout)
            {
                return ReadNested(layout, rows, validity);
            }

            var data = ReadNextBuffer();
            return field.ByteWidth switch
            {
                _ when field.DictionaryId is { } id => ReadIndices(validity, data, rows, field, dictionaries?.GetValueOrDefault(id), ordinal),
                ArrowIpcField.BooleanWidth => ReadBooleans(validity, data, rows, field.Name),
                _ when field.FixedBinaryWidth is { } width => ReadFixedBinary(validity, data, rows, width, field.Name),
                ArrowIpcField.Utf8Width => ReadVariable(validity, data, ReadNextBuffer(), rows, field.Name, field.LargeOffsets, true),
                ArrowIpcField.BinaryWidth => ReadVariable(validity, data, ReadNextBuffer(), rows, field.Name, field.LargeOffsets, false),
                _ => ReadFixedValues(validity, data, rows, field),
            };
        }

        /// <summary>Reads the parent buffers before recursively decoding children.</summary>
        /// <param name="layout">The nested physical layout.</param>
        /// <param name="rows">The parent length.</param>
        /// <param name="validity">The parent validity bitmap.</param>
        /// <returns>Owned list or struct values.</returns>
        /// <exception cref="FormatException">A child length is invalid.</exception>
        private object?[] ReadNested(ArrowChildLayout layout, int rows, ReadOnlyMemory<byte> validity)
        {
            var offsets = layout.Kind is ListType or LargeListType ? ReadNextBuffer() : ReadOnlyMemory<byte>.Empty;
            if (layout.Kind != StructType)
            {
                var childRows = ReadChildLength();
                ValidateListOffsets(layout, rows, offsets, childRows);
                budget.ConsumeRecords(childRows, 1, true);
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

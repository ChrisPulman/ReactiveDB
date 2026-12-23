// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Arrow IPC dictionary index writing.</summary>
public static partial class ArrowIpc
{
    /// <summary>Tracks a column's ordered dictionary across record batches.</summary>
    /// <param name="maxEntries">Maximum number of distinct non-null values.</param>
    /// <param name="width">Validated signed index width in bytes.</param>
    private sealed class DictionaryColumn(int maxEntries, int width)
    {
        /// <summary>Previously assigned indices using Arrow value equality.</summary>
        private readonly Dictionary<object, int> _indices =
#if NET11_0_OR_GREATER
            [with(ArrowDictionaryComparer.Instance)];
#else
            new(ArrowDictionaryComparer.Instance);
#endif

        /// <summary>Gets the signed index width in bytes.</summary>
        internal int IndexWidth => width;

        /// <summary>Gets newly encountered values awaiting dictionary batch emission.</summary>
        internal List<object?> Pending { get; } = [];

        /// <summary>Gets or sets a value indicating whether the base dictionary has been emitted.</summary>
        internal bool Emitted { get; set; }

        /// <summary>Writes validity and signed dictionary indices for one record batch.</summary>
        /// <param name="values">Owned immutable value snapshots.</param>
        /// <param name="body">Record batch message body.</param>
        /// <param name="buffers">Buffer offset and length words.</param>
        /// <returns>The number of null cells.</returns>
        /// <exception cref="InvalidDataException">The dictionary exceeds its entry limit.</exception>
        internal int Append(ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers)
        {
            var nulls = checked((int)WriteValidity(values, body, buffers, out _));
            var data = ReserveBuffer(body, buffers, checked(values.Length * width));
            for (var row = 0; row < values.Length; row++)
            {
                if (values[row] is not { } value)
                {
                    continue;
                }

                // DateTime equality ignores Kind. Validate before looking up a previously seen timestamp.
                if (value is DateTime timestamp)
                {
                    _ = WriteTimestamp(timestamp);
                }

                if (!_indices.TryGetValue(value, out var index))
                {
                    if (_indices.Count >= maxEntries)
                    {
                        throw new InvalidDataException("The Arrow dictionary exceeds its entry limit.");
                    }

                    index = _indices.Count;
                    _indices.Add(value, index);
                    Pending.Add(value);
                }

                var destination = data.Slice(row * width, width);
                switch (width)
                {
                    case sizeof(sbyte):
                    {
                        destination[0] = checked((byte)(sbyte)index);
                        break;
                    }

                    case sizeof(short):
                    {
                        BinaryPrimitives.WriteInt16LittleEndian(destination, checked((short)index));
                        break;
                    }

                    default:
                    {
                        BinaryPrimitives.WriteInt32LittleEndian(destination, index);
                        break;
                    }
                }
            }

            return nulls;
        }
    }
}

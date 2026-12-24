// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Per-enumeration accounting for Arrow IPC input.</summary>
public static partial class ArrowIpc
{
    /// <summary>Tracks the remaining work across all messages, including replaced dictionaries.</summary>
    /// <param name="limits">Caller limits, or format limits only.</param>
    private sealed class ReadBudget(ArrowReadLimits? limits)
    {
        /// <summary>Encoded bytes left.</summary>
        private long _bytes = limits?.MaxBytes ?? long.MaxValue;

        /// <summary>Record rows left.</summary>
        private long _rows = limits?.MaxRows ?? long.MaxValue;

        /// <summary>Decoded cells left.</summary>
        private long _cells = limits?.MaxCells ?? long.MaxValue;

        /// <summary>Decoded bytes left for compressed batches.</summary>
        private long _decodedBytes = limits?.MaxDecodedBytes ?? long.MaxValue;

        /// <summary>Expected lengths for the current file block, absent in streaming mode.</summary>
        private (int Metadata, long Body)? _block;

        /// <summary>Gets the reusable framing buffer.</summary>
        internal byte[] Prefix { get; } = new byte[PrefixSize];

        /// <summary>Checks the complete file before footer allocation.</summary>
        /// <param name="length">File size including both magic markers.</param>
        /// <exception cref="InvalidDataException">File exceeds the caller limit.</exception>
        internal void CheckFile(long length)
        {
            if (length > _bytes)
            {
                throw new InvalidDataException("Arrow file exceeds the input byte limit.");
            }
        }

        /// <summary>Validates the declared extent before reading a file block.</summary>
        /// <param name="metadata">Metadata length including the message prefix.</param>
        /// <param name="body">Body length.</param>
        /// <param name="available">Distance to the footer.</param>
        /// <exception cref="FormatException">Block crosses the footer or has negative lengths.</exception>
        internal void BeginBlock(int metadata, long body, long available)
        {
            if (metadata < Alignment || body < 0 || body > available - metadata)
            {
                throw new FormatException("Invalid Arrow IPC file block lengths.");
            }

            _block = (metadata, body);
        }

        /// <summary>Reserves framed bytes before allocation.</summary>
        /// <param name="count">Validated length.</param>
        /// <exception cref="InvalidDataException">Insufficient input allowance.</exception>
        internal void ConsumeBytes(int count)
        {
            if (count > _bytes)
            {
                throw new InvalidDataException("Arrow message exceeds the input byte limit.");
            }

            _bytes -= count;
        }

        /// <summary>Reserves decoded bytes from a compressed batch before allocation.</summary>
        /// <param name="count">Decoded byte count, including uncompressed fallback buffers.</param>
        /// <exception cref="InvalidDataException">The count is invalid or exceeds the decoded byte limit.</exception>
        internal void ConsumeDecoded(int count)
        {
            if (count > _decodedBytes)
            {
                throw new InvalidDataException("Arrow batch exceeds the decoded byte limit.");
            }

            _decodedBytes -= count;
        }

        /// <summary>Checks the metadata extent against both framing and caller limits.</summary>
        /// <param name="size">Metadata bytes following the prefix.</param>
        /// <exception cref="FormatException">Inconsistent metadata length.</exception>
        internal void CheckMetadata(int size)
        {
            if (_block is { } block && block.Metadata != size + Alignment)
            {
                throw new FormatException("Arrow IPC metadata length disagrees with its footer block.");
            }

            ConsumeBytes(size);
        }

        /// <summary>Checks body size before allocating its buffer.</summary>
        /// <param name="length">Declared body bytes.</param>
        /// <exception cref="FormatException">Inconsistent body length.</exception>
        internal void CheckBody(int length)
        {
            if (_block is { } block && block.Body != length)
            {
                throw new FormatException("Arrow IPC body length disagrees with its footer block.");
            }

            ConsumeBytes(length);
        }

        /// <summary>Charges a validated batch before allocating any decoded value arrays.</summary>
        /// <param name="rows">Validated batch length.</param>
        /// <param name="columns">Logical field count.</param>
        /// <param name="dictionary">Dictionary entries only consume cells.</param>
        /// <exception cref="InvalidDataException">The row or cell budget is exhausted.</exception>
        internal void ConsumeRecords(int rows, int columns, bool dictionary)
        {
            var records = dictionary ? 0 : rows;
            var cells = (long)rows * columns;
            if (records > _rows || cells > _cells)
            {
                throw new InvalidDataException("Arrow batch exceeds the row or cell limit.");
            }

            _rows -= records;
            _cells -= cells;
        }
    }
}

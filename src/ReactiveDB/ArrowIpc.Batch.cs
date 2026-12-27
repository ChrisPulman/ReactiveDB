// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Arrow IPC record batch decoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Byte width of a binary or UTF-8 view descriptor.</summary>
    private const int ViewSize = 16;

    /// <summary>Maximum number of payload bytes stored inline.</summary>
    private const int InlineViewBytes = 12;

    /// <summary>Bytes repeated from the beginning of each external value.</summary>
    private const int ViewPrefixSize = 4;

    /// <summary>Maximum rows decoded from one record batch.</summary>
    private const int MaximumBatchRows = 16_777_216;

    /// <summary>Size of the FieldNode and Buffer metadata structs.</summary>
    private const int StructSize = 16;

    /// <summary>Offset of the second 64-bit member within a metadata struct.</summary>
    private const int SecondMember = 8;

    /// <summary>Record batch length field.</summary>
    private const int BatchLengthField = 0;

    /// <summary>Record batch nodes vector.</summary>
    private const int BatchNodesField = 1;

    /// <summary>Record batch buffers vector.</summary>
    private const int BatchBuffersField = 2;

    /// <summary>Record batch body compression table.</summary>
    private const int BatchCompressionField = 3;

    /// <summary>Record batch variadic buffer counts vector.</summary>
    private const int BatchVariadicField = 4;

    /// <summary>Byte width of 32-bit value offsets.</summary>
    private const int OffsetWidth = 4;

    /// <summary>Byte width of 16-bit integers.</summary>
    private const int ShortWidth = 2;

    /// <summary>Rejects malformed values without allocating a decoder for each value.</summary>
    private static readonly UTF8Encoding StrictText = new(false, true);

    /// <summary>Decodes and validates every column of a record batch.</summary>
    /// <param name="batch">The record batch table.</param>
    /// <param name="body">The message body.</param>
    /// <param name="fields">The schema fields.</param>
    /// <param name="dictionaries">Dictionary values available at this batch.</param>
    /// <param name="ordinal">Zero-based record batch number.</param>
    /// <param name="budget">Remaining record and cell allowance.</param>
    /// <param name="dictionary">Whether this batch contains dictionary values.</param>
    /// <returns>The row count and decoded columns.</returns>
    /// <exception cref="FormatException">The batch is malformed or inconsistent with its schema.</exception>
    /// <exception cref="NotSupportedException">The batch uses an unsupported codec or method.</exception>
    private static (int Length, object?[][] Columns) ReadBatch(
        ArrowFlatTable batch,
        byte[] body,
        ArrowIpcField[] fields,
        Dictionary<long, List<object?>>? dictionaries,
        long ordinal,
        ReadBudget budget,
        bool dictionary = false)
    {
        var (rows, nodes, buffers, counts) = ReadBatchLayout(batch, fields);
        ValidateNullBody(fields, body);
        budget.ConsumeRecords(rows, fields.Length, dictionary);
        var columns = new object?[fields.Length][];
        var codec = ReadCodec(batch);
        using var decoder = codec == ZstdCodec ? new ZstdSharp.Decompressor() : null;
        var dataBuffers = new BatchBuffers(batch, buffers, body, codec.HasValue, decoder, budget);
        var reader = new BatchReader(batch, nodes, dataBuffers, dictionaries, ordinal, budget, counts) { DeferDictionaries = dictionary };
        for (var column = 0; column < fields.Length; column++)
        {
            columns[column] = reader.Read(fields[column], rows);
        }

        return (rows, columns);
    }

    /// <summary>Decodes a null array without consuming body buffers.</summary>
    /// <param name="rows">The array length.</param>
    /// <param name="nullCount">The declared null count.</param>
    /// <param name="name">The field name for diagnostics.</param>
    /// <returns>An array containing only null values.</returns>
    /// <exception cref="FormatException">The node does not declare every row null.</exception>
    private static object?[] ReadNulls(int rows, long nullCount, string name) =>
        nullCount == rows ? new object?[rows] : throw new FormatException($"Arrow null field '{name}' must declare every row null.");

    /// <summary>Rejects material payload for a schema consisting entirely of null arrays.</summary>
    /// <param name="fields">The schema fields.</param>
    /// <param name="body">The record batch body.</param>
    /// <exception cref="FormatException">A null-only batch carries a body.</exception>
    private static void ValidateNullBody(ArrowIpcField[] fields, byte[] body)
    {
        if (body.Length == 0 || fields.Length == 0)
        {
            return;
        }

        foreach (var field in fields)
        {
            if (!field.IsNullType || field.DictionaryId.HasValue)
            {
                return;
            }
        }

        throw new FormatException("Arrow null-only record batches must have an empty body.");
    }

    /// <summary>Validates a field node against its batch and schema.</summary>
    /// <param name="length">The node length.</param>
    /// <param name="rows">The batch length.</param>
    /// <param name="nullCount">The declared null count.</param>
    /// <param name="field">The logical field.</param>
    /// <exception cref="FormatException">The node is inconsistent with its batch or schema.</exception>
    private static void ValidateFieldNode(long length, int rows, long nullCount, in ArrowIpcField field)
    {
        if (length != rows || nullCount < 0 || nullCount > rows || (nullCount != 0 && !field.Nullable))
        {
            throw new FormatException($"Invalid Arrow field node for field '{field.Name}'.");
        }
    }

    /// <summary>Decodes a fixed-width logical value layout.</summary>
    /// <param name="validity">The validated bitmap.</param>
    /// <param name="data">The value buffer.</param>
    /// <param name="rows">The array length.</param>
    /// <param name="field">The logical field.</param>
    /// <returns>Boxed values with nulls.</returns>
    private static object?[] ReadFixedValues(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> data, int rows, in ArrowIpcField field) => field switch
    {
        { DecimalType: not null } => ReadDecimals(validity, data, rows, field),
        { IntervalUnit: not null } => ReadIntervals(validity, data, rows, field),
        { TemporalKind: not 0 } => ReadTemporal(validity, data, rows, field),
        { Floating: true } => ReadFloats(validity, data, rows, field),
        _ => ReadIntegers(validity, data, rows, field),
    };

    /// <summary>Validates record batch dimensions against the schema.</summary>
    /// <param name="batch">The record batch table.</param>
    /// <param name="fields">The schema fields.</param>
    /// <returns>The row count and the first node and buffer struct positions.</returns>
    /// <exception cref="FormatException">The batch dimensions do not match the schema.</exception>
    private static (int Rows, int Nodes, int Buffers, int Counts) ReadBatchLayout(ArrowFlatTable batch, ArrowIpcField[] fields)
    {
        var length = batch.ReadInt64(BatchLengthField);
        var (nodes, nodeCount) = batch.ReadVector(BatchNodesField, StructSize);
        var (buffers, bufferCount) = batch.ReadVector(BatchBuffersField, StructSize);
        var expectedBuffers = 0L;
        var expectedNodes = 0L;
        var expectedViews = 0L;
        foreach (var field in fields)
        {
            expectedBuffers += field.BufferCount;
            expectedNodes += field.NodeCount;
            expectedViews += field.DictionaryId.HasValue ? 0 : field.ViewCount;
        }

        var counts = ReadViewCounts(batch, expectedViews, bufferCount, ref expectedBuffers);
        if (length is < 0 or > MaximumBatchRows
            || nodeCount != expectedNodes
            || bufferCount != expectedBuffers)
        {
            throw new FormatException("Arrow record batch metadata does not match its schema.");
        }

        return ((int)length, nodes, buffers, counts);
    }

    /// <summary>Checks each variable buffer count before reading any column.</summary>
    /// <param name="batch">Record metadata.</param>
    /// <param name="expectedViews">Physical view field count.</param>
    /// <param name="bufferCount">Total buffers.</param>
    /// <param name="expectedBuffers">Schema buffer total.</param>
    /// <returns>Start of the validated count vector.</returns>
    /// <exception cref="FormatException">A count does not fit the batch.</exception>
    private static int ReadViewCounts(ArrowFlatTable batch, long expectedViews, int bufferCount, ref long expectedBuffers)
    {
        var (variadic, variadicCount) = batch.ReadVector(BatchVariadicField, sizeof(long));
        if (variadicCount != expectedViews)
        {
            throw new FormatException("Arrow record batch metadata does not match its schema: invalid variadic count vector.");
        }

        for (var index = 0; index < variadicCount; index++)
        {
            var count = batch.ReadInlineInt64(variadic + (index * sizeof(long)));
            if (count < 0 || count > bufferCount || expectedBuffers > bufferCount - count)
            {
                throw new FormatException("Arrow variadic buffer count exceeds its buffer metadata.");
            }

            expectedBuffers += count;
        }

        return variadic;
    }

    /// <summary>Resolves one aligned body buffer.</summary>
    /// <param name="batch">The record batch table.</param>
    /// <param name="buffers">The first buffer struct position.</param>
    /// <param name="index">The zero-based buffer index.</param>
    /// <param name="body">The message body.</param>
    /// <returns>The buffer bytes.</returns>
    /// <exception cref="FormatException">The buffer lies outside the body or is misaligned.</exception>
    private static ReadOnlyMemory<byte> Slice(ArrowFlatTable batch, int buffers, int index, byte[] body)
    {
        var position = buffers + (index * StructSize);
        var offset = batch.ReadInlineInt64(position);
        var length = batch.ReadInlineInt64(position + SecondMember);
        if (offset < 0 || length < 0 || offset > body.Length || length > body.Length - offset || offset % Alignment != 0)
        {
            throw new FormatException("Arrow record batch buffer exceeds its message body.");
        }

        return body.AsMemory((int)offset, (int)length);
    }

    /// <summary>Validates a validity bitmap against its declared null count.</summary>
    /// <param name="bitmap">The bitmap, empty when every slot is valid.</param>
    /// <param name="rows">The array length.</param>
    /// <param name="nullCount">The declared null count.</param>
    /// <param name="name">The field name for diagnostics.</param>
    /// <returns>The validated bitmap.</returns>
    /// <exception cref="FormatException">The bitmap is too short or disagrees with the null count.</exception>
    private static ReadOnlyMemory<byte> ReadValidity(ReadOnlyMemory<byte> bitmap, int rows, long nullCount, string name)
    {
        if (bitmap.IsEmpty)
        {
            return nullCount == 0 ? bitmap : throw new FormatException($"Arrow field '{name}' declares nulls without a validity bitmap.");
        }

        if (bitmap.Length < BitmapBytes(rows))
        {
            throw new FormatException($"Arrow validity bitmap for field '{name}' is too short.");
        }

        var nulls = 0L;
        var bits = bitmap.Span;
        for (var row = 0; row < rows; row++)
        {
            nulls += IsSet(bits, row) ? 0 : 1;
        }

        return nulls == nullCount ? bitmap : throw new FormatException($"Arrow validity bitmap for field '{name}' disagrees with its null count.");
    }

    /// <summary>Decodes bit-packed Boolean values.</summary>
    /// <param name="validity">The validated bitmap.</param>
    /// <param name="data">The value bitmap.</param>
    /// <param name="rows">The array length.</param>
    /// <param name="name">The field name for diagnostics.</param>
    /// <returns>Boxed values with nulls.</returns>
    /// <exception cref="FormatException">The value buffer is too short.</exception>
    private static object?[] ReadBooleans(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> data, int rows, string name)
    {
        if (data.Length < BitmapBytes(rows))
        {
            throw new FormatException($"Arrow Boolean buffer for field '{name}' is too short.");
        }

        var values = new object?[rows];
        var valid = validity.Span;
        var bits = data.Span;
        for (var row = 0; row < rows; row++)
        {
            values[row] = IsNull(valid, row) ? null : IsSet(bits, row);
        }

        return values;
    }

    /// <summary>Decodes fixed-width little-endian integers.</summary>
    /// <param name="validity">The validated bitmap.</param>
    /// <param name="data">The value buffer.</param>
    /// <param name="rows">The array length.</param>
    /// <param name="field">The integer field.</param>
    /// <returns>Boxed values with nulls.</returns>
    /// <exception cref="FormatException">The value buffer is too short.</exception>
    private static object?[] ReadIntegers(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> data, int rows, in ArrowIpcField field)
    {
        var width = field.ByteWidth;
        if (data.Length < (long)rows * width)
        {
            throw new FormatException($"Arrow integer buffer for field '{field.Name}' is too short.");
        }

        var values = new object?[rows];
        var valid = validity.Span;
        var bytes = data.Span;
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(valid, row))
            {
                continue;
            }

            var value = bytes.Slice(row * width, width);
            values[row] = (width, field.Signed) switch
            {
                (sizeof(byte), true) => (sbyte)value[0],
                (sizeof(byte), false) => value[0],
                (ShortWidth, true) => BinaryPrimitives.ReadInt16LittleEndian(value),
                (ShortWidth, false) => BinaryPrimitives.ReadUInt16LittleEndian(value),
                (sizeof(int), true) => BinaryPrimitives.ReadInt32LittleEndian(value),
                (sizeof(int), false) => BinaryPrimitives.ReadUInt32LittleEndian(value),
                (_, true) => BinaryPrimitives.ReadInt64LittleEndian(value),
                _ => (object)BinaryPrimitives.ReadUInt64LittleEndian(value),
            };
        }

        return values;
    }

    /// <summary>Decodes little-endian IEEE 754 values, preserving every bit pattern including signed zero and NaN payloads.</summary>
    /// <param name="validity">The validated bitmap.</param>
    /// <param name="data">The value buffer.</param>
    /// <param name="rows">The array length.</param>
    /// <param name="field">The floating-point field.</param>
    /// <returns>Boxed <see cref="Half"/>, <see cref="float"/> or <see cref="double"/> values with nulls.</returns>
    /// <exception cref="FormatException">The value buffer is too short.</exception>
    private static object?[] ReadFloats(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> data, int rows, in ArrowIpcField field)
    {
        var width = field.ByteWidth;
        if (data.Length < (long)rows * width)
        {
            throw new FormatException($"Arrow floating-point buffer for field '{field.Name}' is too short.");
        }

        var values = new object?[rows];
        var valid = validity.Span;
        var bytes = data.Span;
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(valid, row))
            {
                continue;
            }

            var value = bytes.Slice(row * width, width);
            values[row] = width switch
            {
                ShortWidth => BinaryPrimitives.ReadHalfLittleEndian(value),
                sizeof(float) => BinaryPrimitives.ReadSingleLittleEndian(value),
                _ => (object)BinaryPrimitives.ReadDoubleLittleEndian(value),
            };
        }

        return values;
    }

    /// <summary>Decodes variable binary or UTF-8 values with signed 32-bit or 64-bit offsets.</summary>
    /// <param name="validity">The validated bitmap.</param>
    /// <param name="offsets">The offsets buffer.</param>
    /// <param name="data">The value bytes.</param>
    /// <param name="rows">The array length.</param>
    /// <param name="name">The field name for diagnostics.</param>
    /// <param name="largeOffsets">Whether offsets occupy 64 bits.</param>
    /// <param name="text">Whether values contain UTF-8 text.</param>
    /// <returns>Strings or byte arrays with nulls.</returns>
    /// <exception cref="FormatException">Offsets are invalid or a value is not UTF-8.</exception>
    private static object?[] ReadVariable(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> offsets, ReadOnlyMemory<byte> data, int rows, string name, bool largeOffsets, bool text)
    {
        var values = new object?[rows];
        if (rows == 0)
        {
            return values;
        }

        var offsetWidth = largeOffsets ? sizeof(long) : OffsetWidth;
        if (offsets.Length < ((long)rows + 1) * offsetWidth)
        {
            throw new FormatException($"Arrow offsets buffer for field '{name}' is too short.");
        }

        var valid = validity.Span;
        var positions = offsets.Span;
        var bytes = data.Span;
        var start = ReadOffset(positions, largeOffsets);
        for (var row = 0; row < rows; row++)
        {
            var position = positions[((row + 1) * offsetWidth)..];
            var end = ReadOffset(position, largeOffsets);
            if (start < 0 || end < start || end > bytes.Length)
            {
                throw new FormatException($"Invalid Arrow {(text ? "string" : "binary")} offsets for field '{name}'.");
            }

            if (!IsNull(valid, row))
            {
                values[row] = DecodeVariable(bytes[(int)start..(int)end], text, name);
            }

            start = end;
        }

        return values;
    }

    /// <summary>Reads a signed offset before range checking.</summary>
    /// <param name="position">Offset bytes.</param>
    /// <param name="large">Whether offsets are 64-bit.</param>
    /// <returns>The offset without narrowing.</returns>
    private static long ReadOffset(ReadOnlySpan<byte> position, bool large) =>
        large ? BinaryPrimitives.ReadInt64LittleEndian(position) : BinaryPrimitives.ReadInt32LittleEndian(position);

    /// <summary>Decodes one non-null variable cell.</summary>
    /// <param name="bytes">Cell payload.</param>
    /// <param name="text">Whether the cell is UTF-8.</param>
    /// <param name="name">Field name.</param>
    /// <returns>An owned cell.</returns>
    /// <exception cref="FormatException">The payload is invalid UTF-8.</exception>
    private static object DecodeVariable(ReadOnlySpan<byte> bytes, bool text, string name)
    {
        try
        {
            return text ? StrictText.GetString(bytes) : bytes.ToArray();
        }
        catch (DecoderFallbackException exception)
        {
            throw new FormatException($"Arrow field '{name}' contains invalid UTF-8.", exception);
        }
    }

    /// <summary>Calculates the bytes needed for one bit per row.</summary>
    /// <param name="rows">The array length.</param>
    /// <returns>The required bitmap byte count.</returns>
    private static int BitmapBytes(int rows) => (rows + BitsPerByte - 1) / BitsPerByte;

    /// <summary>Tests a least-significant-bit-first bitmap bit.</summary>
    /// <param name="bits">The bitmap.</param>
    /// <param name="row">The zero-based bit index.</param>
    /// <returns>Whether the bit is set.</returns>
    private static bool IsSet(ReadOnlySpan<byte> bits, int row) => (bits[row / BitsPerByte] & (1 << (row % BitsPerByte))) != 0;

    /// <summary>Tests whether a slot is null under a validated bitmap.</summary>
    /// <param name="validity">The validated bitmap, empty when every slot is valid.</param>
    /// <param name="row">The zero-based slot.</param>
    /// <returns>Whether the slot is null.</returns>
    private static bool IsNull(ReadOnlySpan<byte> validity, int row) => !validity.IsEmpty && !IsSet(validity, row);
}

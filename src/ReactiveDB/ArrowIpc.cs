// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Reads a bounded subset of the Apache Arrow IPC streaming format from caller-owned streams.</summary>
public static partial class ArrowIpc
{
    /// <summary>Encapsulated message continuation marker.</summary>
    private const uint Continuation = 0xFFFF_FFFF;

    /// <summary>The first four bytes of the Arrow IPC file magic, ARRO, read little-endian.</summary>
    private const uint FileMagic = 0x4F52_5241;

    /// <summary>Width of the continuation marker and metadata length prefixes.</summary>
    private const int PrefixSize = 4;

    /// <summary>Required alignment of metadata lengths and body buffer offsets.</summary>
    private const int Alignment = 8;

    /// <summary>Maximum metadata allocation: 16 MiB.</summary>
    private const int MaximumMetadataBytes = 16_777_216;

    /// <summary>Maximum message body allocation: 256 MiB.</summary>
    private const int MaximumBodyBytes = 268_435_456;

    /// <summary>Metadata version V4, the first version using the current framing.</summary>
    private const short VersionV4 = 3;

    /// <summary>Metadata version V5.</summary>
    private const short VersionV5 = 4;

    /// <summary>Message table version field.</summary>
    private const int MessageVersionField = 0;

    /// <summary>Message table header union type field.</summary>
    private const int MessageHeaderTypeField = 1;

    /// <summary>Message table header union value field.</summary>
    private const int MessageHeaderField = 2;

    /// <summary>Message table body length field.</summary>
    private const int MessageBodyLengthField = 3;

    /// <summary>Schema message header type.</summary>
    private const byte SchemaHeader = 1;

    /// <summary>Dictionary batch message header type.</summary>
    private const byte DictionaryHeader = 2;

    /// <summary>Record batch message header type.</summary>
    private const byte RecordBatchHeader = 3;

    /// <summary>Reads rows from a caller-owned Arrow IPC stream without seeking.</summary>
    /// <param name="source">The readable stream, which remains open.</param>
    /// <param name="cancellationToken">The token used to cancel reading and enumeration.</param>
    /// <returns>Rows in batch order, keyed by top-level field name.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The stream is unreadable.</exception>
    /// <exception cref="FormatException">The stream framing, metadata or buffers are invalid.</exception>
    /// <exception cref="NotSupportedException">The stream uses a valid Arrow feature outside the supported subset.</exception>
    /// <remarks>
    /// Supported fields are top-level nullable or non-nullable signed and unsigned integers of 8, 16, 32 and 64 bits,
    /// HALF, SINGLE and DOUBLE floating-point values as <see cref="Half"/>, <see cref="float"/> and <see cref="double"/>,
    /// Booleans, binary values and UTF-8 strings with 32-bit offsets. Dictionary encoding is supported. Body compression, nested types, big-endian
    /// data and the Arrow IPC file format raise <see cref="NotSupportedException"/>.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadStreamAsync(Stream source, CancellationToken cancellationToken) =>
        ReadRowsAsync(ReadBatchesAsync(source, cancellationToken), cancellationToken);

    /// <summary>Reads typed, managed record batches from a caller-owned Arrow IPC stream.</summary>
    /// <param name="source">Readable stream, which remains open.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Independent batches in stream order. Slices share each batch's column storage.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The source is unreadable.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<ArrowManagedBatch> ReadBatchesAsync(Stream source, CancellationToken cancellationToken) =>
        ReadBatchesCore(source, null, cancellationToken);

    /// <summary>Validates the input before starting a bounded or default reader.</summary>
    /// <param name="source">Caller-owned IPC input.</param>
    /// <param name="limits">Optional per-enumeration limits.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Decoded batches.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The source lacks a required stream capability.</exception>
    private static IAsyncEnumerable<ArrowManagedBatch> ReadBatchesCore(Stream source, ArrowReadLimits? limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("A readable stream is required.", nameof(source));
        }

        return DecodeBatchesAsync(source, limits, cancellationToken);
    }

    /// <summary>Materializes rows for callers using the row API.</summary>
    /// <param name="batches">Full batches from the stream decoder.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Rows keyed by field name.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRowsAsync(
        IAsyncEnumerable<ArrowManagedBatch> batches,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var batch in batches.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            for (var row = 0; row < batch.Length; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return ReadRow(batch.Fields, batch.Columns, row);
            }
        }
    }

    /// <summary>Enumerates validated record batches in stream order.</summary>
    /// <param name="source">The readable stream, which remains open.</param>
    /// <param name="limits">Optional per-enumeration limits.</param>
    /// <param name="cancellationToken">The token used to cancel reading and enumeration.</param>
    /// <returns>Validated record batches.</returns>
    /// <exception cref="FormatException">The stream contains no schema.</exception>
    private static async IAsyncEnumerable<ArrowManagedBatch> DecodeBatchesAsync(
        Stream source,
        ArrowReadLimits? limits,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var budget = new ReadBudget(limits);
        ArrowIpcField[]? fields = null;
        Dictionary<long, List<object?>>? dictionaries = null;
        var ordinal = 0L;
        while (await ReadMessageAsync(source, fields is not null, budget, cancellationToken).ConfigureAwait(false) is { } message)
        {
            if (fields is null)
            {
                fields = ReadSchema(message.Header);
                continue;
            }

            if (message.HeaderType == DictionaryHeader)
            {
                ReadDictionary(message.Header, message.Body, fields, dictionaries ??= [], null, budget);
                continue;
            }

            var (length, columns) = ReadBatch(message.Header, message.Body, fields, dictionaries, ordinal, budget);
            ordinal++;
            yield return new ArrowManagedBatch(fields, columns, 0, length);
        }

        if (fields is null)
        {
            throw new FormatException("The Arrow IPC stream ended before its schema message.");
        }
    }

    /// <summary>Reads one encapsulated message, returning null at end of stream.</summary>
    /// <param name="source">The readable stream.</param>
    /// <param name="hasSchema">Whether the schema has been read.</param>
    /// <param name="budget">Remaining input budget.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The message header table and body, or null after the end-of-stream marker or a clean end.</returns>
    /// <exception cref="FormatException">The framing is invalid or truncated.</exception>
    /// <exception cref="NotSupportedException">The framing or message is outside the supported subset.</exception>
    private static async ValueTask<(ArrowFlatTable Header, byte[] Body, byte HeaderType)?> ReadMessageAsync(
        Stream source,
        bool hasSchema,
        ReadBudget budget,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var prefix = budget.Prefix;
        var read = await source.ReadAtLeastAsync(prefix, PrefixSize, false, cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            return null;
        }

        if (read < PrefixSize)
        {
            throw Truncated();
        }

        var marker = BinaryPrimitives.ReadUInt32LittleEndian(prefix);
        if (marker == FileMagic)
        {
            throw new NotSupportedException("The Arrow IPC file format is not supported; supply an Arrow IPC stream.");
        }

        if (marker != Continuation)
        {
            throw new FormatException("Expected an Arrow IPC continuation marker; pre-0.15 streams without markers are not supported.");
        }

        budget.ConsumeBytes(Alignment);
        await ReadExactAsync(source, prefix, cancellationToken).ConfigureAwait(false);
        var size = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (size == 0)
        {
            return null;
        }

        if (size is < 0 or > MaximumMetadataBytes || size % Alignment != 0)
        {
            throw new FormatException("Invalid Arrow IPC metadata length.");
        }

        budget.CheckMetadata(size);
        var metadata = new byte[size];
        await ReadExactAsync(source, metadata, cancellationToken).ConfigureAwait(false);
        var (header, bodyLength, headerType) = ReadMessage(metadata, hasSchema);
        budget.CheckBody(bodyLength);
        var body = new byte[bodyLength];
        await ReadExactAsync(source, body, cancellationToken).ConfigureAwait(false);
        return (header, body, headerType);
    }

    /// <summary>Validates a message table before its body is allocated.</summary>
    /// <param name="metadata">The message metadata.</param>
    /// <param name="hasSchema">Whether the schema has been read.</param>
    /// <returns>The header table and validated body length.</returns>
    /// <exception cref="FormatException">The message is malformed or out of order.</exception>
    /// <exception cref="NotSupportedException">The message version or type is unsupported.</exception>
    private static (ArrowFlatTable Header, int BodyLength, byte HeaderType) ReadMessage(byte[] metadata, bool hasSchema)
    {
        var message = ArrowFlatTable.Root(metadata);
        var version = message.ReadInt16(MessageVersionField);
        if (version is not (VersionV4 or VersionV5))
        {
            throw new NotSupportedException($"Arrow metadata version {version + 1} is not supported; versions 4 and 5 are supported.");
        }

        var headerType = message.ReadByte(MessageHeaderTypeField);
        ValidateHeader(headerType, hasSchema);

        var header = message.ReadTable(MessageHeaderField) ?? throw new FormatException("The Arrow IPC message has no header.");
        var bodyLength = message.ReadInt64(MessageBodyLengthField);
        if (bodyLength is < 0 or > MaximumBodyBytes || (headerType == SchemaHeader && bodyLength != 0))
        {
            throw new FormatException("Invalid Arrow IPC message body length.");
        }

        return (header, (int)bodyLength, headerType);
    }

    /// <summary>Fills a buffer, converting a premature end into a format error.</summary>
    /// <param name="source">The readable stream.</param>
    /// <param name="buffer">The buffer to fill.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the buffer is full.</returns>
    /// <exception cref="FormatException">The stream ended early.</exception>
    private static async ValueTask ReadExactAsync(Stream source, byte[] buffer, CancellationToken cancellationToken)
    {
        if (await source.ReadAtLeastAsync(buffer, buffer.Length, false, cancellationToken).ConfigureAwait(false) < buffer.Length)
        {
            throw Truncated();
        }
    }

    /// <summary>Creates the truncated-stream error.</summary>
    /// <returns>The format exception.</returns>
    private static FormatException Truncated() => new("The Arrow IPC stream ended inside a message.");

    /// <summary>Builds one row from decoded columns.</summary>
    /// <param name="fields">The schema fields.</param>
    /// <param name="columns">Decoded column values.</param>
    /// <param name="row">The zero-based row within the batch.</param>
    /// <returns>The row keyed by field name.</returns>
    private static Dictionary<string, object?> ReadRow(ArrowIpcField[] fields, object?[][] columns, int row)
    {
        var values = new Dictionary<string, object?>(fields.Length, StringComparer.Ordinal);
        for (var column = 0; column < fields.Length; column++)
        {
            var value = columns[column][row];
            values.Add(fields[column].Name, fields[column].DictionaryId.HasValue && value is byte[] bytes ? bytes.Clone() : value);
        }

        return values;
    }

    /// <summary>Checks message order before reading buffers.</summary>
    /// <param name="headerType">Message kind.</param>
    /// <param name="hasSchema">Whether a schema has already been read.</param>
    /// <exception cref="FormatException">Invalid message kind or order.</exception>
    private static void ValidateHeader(byte headerType, bool hasSchema)
    {
        switch (headerType)
        {
            case SchemaHeader when hasSchema:
                throw new FormatException("The Arrow IPC stream contains more than one schema message.");
            case RecordBatchHeader or DictionaryHeader when !hasSchema:
                throw new FormatException("The Arrow IPC stream must begin with a schema message.");
            case SchemaHeader or RecordBatchHeader or DictionaryHeader:
                break;
            default:
                throw new FormatException($"Unexpected Arrow IPC message header type {headerType}.");
        }
    }
}

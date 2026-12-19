// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Arrow IPC file format reading.</summary>
public static partial class ArrowIpc
{
    /// <summary>Footer table version field.</summary>
    private const int FooterVersionField = 0;

    /// <summary>Footer table schema field.</summary>
    private const int FooterSchemaField = 1;

    /// <summary>Footer table dictionary blocks field.</summary>
    private const int FooterDictionariesField = 2;

    /// <summary>Footer table record batch blocks field.</summary>
    private const int FooterBatchesField = 3;

    /// <summary>Width of the unpadded ARROW1 magic.</summary>
    private const int MagicSize = 6;

    /// <summary>Reads rows from a caller-owned Arrow IPC file using its footer schema and record batch blocks.</summary>
    /// <param name="source">The readable, seekable stream, which remains open.</param>
    /// <param name="cancellationToken">The token used to cancel reading and enumeration.</param>
    /// <returns>Rows in footer block order, keyed by top-level field name.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The stream is unreadable or not seekable.</exception>
    /// <exception cref="FormatException">The magic, footer, blocks or messages are invalid.</exception>
    /// <exception cref="NotSupportedException">The file uses a valid Arrow feature outside the supported subset.</exception>
    /// <remarks>The supported types and limits match <see cref="ReadStreamAsync"/>. Dictionary blocks raise <see cref="NotSupportedException"/>.</remarks>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadFileAsync(Stream source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(source));
        }

        return ReadFileRowsAsync(source, cancellationToken);
    }

    /// <summary>Validates the file framing and footer, then decodes each record batch block.</summary>
    /// <param name="source">The seekable stream.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Rows keyed by field name.</returns>
    /// <exception cref="FormatException">The file is malformed.</exception>
    /// <exception cref="NotSupportedException">The file contains dictionary blocks.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadFileRowsAsync(
        Stream source,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var (footer, footerStart) = await ReadFooterAsync(source, cancellationToken).ConfigureAwait(false);
        var fields = ReadSchema(footer.ReadTable(FooterSchemaField) ?? throw new FormatException("The Arrow IPC file footer has no schema."));
        if (footer.ReadVector(FooterDictionariesField, BlockSize).Count != 0)
        {
            throw new NotSupportedException("Arrow dictionary batches are not supported.");
        }

        var (blocks, count) = footer.ReadVector(FooterBatchesField, BlockSize);
        var prefix = new byte[PrefixSize];
        for (var block = 0; block < count; block++)
        {
            var offset = footer.ReadInlineInt64(blocks + (block * BlockSize));
            if (offset < FileMagicBytes.Length || offset >= footerStart)
            {
                throw new FormatException("Arrow IPC file block lies outside the record batch region.");
            }

            source.Position = offset;
            var message = await ReadMessageAsync(source, prefix, true, cancellationToken).ConfigureAwait(false);
            if (message is not { } batch || source.Position > footerStart)
            {
                throw new FormatException("Arrow IPC file block does not contain a record batch.");
            }

            var (length, columns) = ReadBatch(batch.Header, batch.Body, fields);
            for (var row = 0; row < length; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return ReadRow(fields, columns, row);
            }
        }
    }

    /// <summary>Validates both magic markers and reads the footer table.</summary>
    /// <param name="source">The seekable stream.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The footer table and the position where it starts.</returns>
    /// <exception cref="FormatException">The framing or footer length is invalid.</exception>
    /// <exception cref="NotSupportedException">The footer metadata version is unsupported.</exception>
    private static async ValueTask<(ArrowFlatTable Footer, long Start)> ReadFooterAsync(Stream source, CancellationToken cancellationToken)
    {
        var trailerSize = PrefixSize + MagicSize;
        var length = source.Length;
        var head = new byte[MagicSize];
        var trailer = new byte[trailerSize];
        if (length < FileMagicBytes.Length + trailerSize)
        {
            throw new FormatException("The Arrow IPC file is too short.");
        }

        source.Position = 0;
        await ReadExactAsync(source, head, cancellationToken).ConfigureAwait(false);
        source.Position = length - trailerSize;
        await ReadExactAsync(source, trailer, cancellationToken).ConfigureAwait(false);
        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(trailer);
        var start = length - trailerSize - footerLength;
        if (!head.AsSpan().SequenceEqual(FileMagicBytes.AsSpan(0, MagicSize)) || !trailer.AsSpan(PrefixSize).SequenceEqual(head)
            || footerLength is <= 0 or > MaximumMetadataBytes || start < FileMagicBytes.Length)
        {
            throw new FormatException("Invalid Arrow IPC file magic or footer length.");
        }

        var metadata = new byte[footerLength];
        source.Position = start;
        await ReadExactAsync(source, metadata, cancellationToken).ConfigureAwait(false);
        var footer = ArrowFlatTable.Root(metadata);
        var version = footer.ReadInt16(FooterVersionField);
        if (version is not (VersionV4 or VersionV5))
        {
            throw new NotSupportedException($"Arrow metadata version {version + 1} is not supported; versions 4 and 5 are supported.");
        }

        return (footer, start);
    }
}

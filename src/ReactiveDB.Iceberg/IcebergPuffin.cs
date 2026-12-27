// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Loads deletion vectors after comparing the file footer with the manifest entry.</summary>
/// <param name="resolver">Opens paths from table metadata.</param>
internal sealed class IcebergPuffin(Func<string, CancellationToken, ValueTask<Stream>> resolver)
{
    /// <summary>Little-endian form of the four file identifier bytes.</summary>
    private const uint Magic = 0x3141_4650;

    /// <summary>Bytes of the file identifier.</summary>
    private const int MagicSize = 4;

    /// <summary>Bytes after the footer payload: payload size, flags and identifier.</summary>
    private const int TailSize = 12;

    /// <summary>Offset of the flags in the tail.</summary>
    private const int FlagsOffset = 4;

    /// <summary>Offset of the identifier in the tail.</summary>
    private const int TailMagicOffset = 8;

    /// <summary>Loads one deletion vector.</summary>
    /// <param name="entry">Manifest entry, or null when the data file has no deletion vector.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>A cursor over the deleted rows, or null.</returns>
    /// <exception cref="FormatException">The file is truncated, corrupt or does not match the manifest.</exception>
    /// <exception cref="NotSupportedException">The stream is not seekable or the footer is compressed.</exception>
    internal async ValueTask<RawDeletionCursor?> LoadAsync(IcebergDeletionVector? entry, CancellationToken token)
    {
        if (entry is null)
        {
            return null;
        }

        await using var stream = await resolver(entry.Path, token).ConfigureAwait(false);
        if (!stream.CanSeek)
        {
            throw new NotSupportedException("Iceberg deletion vectors require a seekable stream.");
        }

        if (stream.Length != entry.FileSize)
        {
            throw new FormatException("An Iceberg deletion vector file has another size than its manifest declares.");
        }

        var end = await ValidateFooterAsync(stream, entry, token).ConfigureAwait(false);
        if (entry.Offset < MagicSize || entry.Size < RawDeletionBitmap.FrameOverhead || entry.Size > end - entry.Offset)
        {
            throw new FormatException("An Iceberg deletion vector range is outside its file.");
        }

        var frame = new byte[entry.Size];
        stream.Position = entry.Offset;
        await stream.ReadExactlyAsync(frame, token).ConfigureAwait(false);
        return new(RawDeletionBitmap.ParseFrame(frame, entry.Cardinality));
    }

    /// <summary>Reads the footer and checks its blob description.</summary>
    /// <param name="stream">Seekable file.</param>
    /// <param name="entry">Manifest entry.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Offset after the last blob byte.</returns>
    /// <exception cref="FormatException">The footer is malformed.</exception>
    /// <exception cref="NotSupportedException">The footer is compressed.</exception>
    private static async ValueTask<long> ValidateFooterAsync(Stream stream, IcebergDeletionVector entry, CancellationToken token)
    {
        var limit = stream.Length - TailSize - MagicSize;
        if (limit < MagicSize)
        {
            throw new FormatException("An Iceberg deletion vector file is too short for a Puffin footer.");
        }

        var tail = new byte[TailSize];
        stream.Position = limit + MagicSize;
        await stream.ReadExactlyAsync(tail, token).ConfigureAwait(false);
        var size = BinaryPrimitives.ReadInt32LittleEndian(tail);
        if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(TailMagicOffset)) != Magic || size < 0 || size > limit - MagicSize)
        {
            throw new FormatException("An Iceberg deletion vector file does not have a valid Puffin footer.");
        }

        if (BinaryPrimitives.ReadInt32LittleEndian(tail.AsSpan(FlagsOffset)) != 0)
        {
            throw new NotSupportedException("Compressed Puffin footers are unsupported.");
        }

        var footer = new byte[MagicSize + size];
        stream.Position = limit - size;
        await stream.ReadExactlyAsync(footer, token).ConfigureAwait(false);
        var head = new byte[MagicSize];
        stream.Position = 0;
        await stream.ReadExactlyAsync(head, token).ConfigureAwait(false);
        if (BinaryPrimitives.ReadUInt32LittleEndian(footer) != Magic || BinaryPrimitives.ReadUInt32LittleEndian(head) != Magic)
        {
            throw new FormatException("An Iceberg deletion vector file does not have the Puffin file identifier.");
        }

        using var document = JsonDocument.Parse(footer.AsMemory(MagicSize));
        ValidateBlob(document.RootElement, entry);
        return limit - size;
    }

    /// <summary>Finds the blob of the manifest entry.</summary>
    /// <param name="footer">Footer payload.</param>
    /// <param name="entry">Manifest entry.</param>
    /// <exception cref="FormatException">The footer has no matching blob.</exception>
    private static void ValidateBlob(JsonElement footer, IcebergDeletionVector entry)
    {
        if (footer.ValueKind != JsonValueKind.Object || !footer.TryGetProperty("blobs", out var blobs) || blobs.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("A Puffin footer requires a blobs array.");
        }

        foreach (var blob in blobs.EnumerateArray())
        {
            if (IcebergTable.RequiredInteger(blob, "offset") == entry.Offset && IcebergTable.RequiredInteger(blob, "length") == entry.Size && Matches(blob, entry))
            {
                return;
            }
        }

        throw new FormatException("A Puffin footer does not describe the deletion vector of the manifest entry.");
    }

    /// <summary>Compares a blob at the expected position with the manifest entry.</summary>
    /// <param name="blob">Blob description.</param>
    /// <param name="entry">Manifest entry.</param>
    /// <returns>Whether the data file and the cardinality match.</returns>
    /// <exception cref="NotSupportedException">The blob has another type or is compressed.</exception>
    private static bool Matches(JsonElement blob, IcebergDeletionVector entry)
    {
        var type = IcebergTable.RequiredText(blob, "type");
        if (type != "deletion-vector-v1" || (blob.TryGetProperty("compression-codec", out var codec) && codec.ValueKind != JsonValueKind.Null))
        {
            throw new NotSupportedException($"The Puffin blob type '{type}' or its compression is unsupported for Iceberg deletes.");
        }

        return blob.TryGetProperty("properties", out var properties)
            && IcebergTable.RequiredText(properties, "referenced-data-file") == entry.DataPath
            && IcebergTable.RequiredText(properties, "cardinality") == entry.Cardinality.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

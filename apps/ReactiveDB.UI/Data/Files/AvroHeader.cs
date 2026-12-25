// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Files;

/// <summary>The beginning of an Avro file, which holds its schema, and the sizes of its blocks.</summary>
/// <param name="Schema">Schema as JSON.</param>
/// <param name="Codec">Compression, such as <c>deflate</c>.</param>
/// <param name="Metadata">Further entries.</param>
/// <param name="End">Offset of the first block.</param>
internal sealed record AvroHeader(string Schema, string Codec, IReadOnlyList<(string Name, byte[] Value)> Metadata, long End)
{
    /// <summary>Length of the mark between blocks.</summary>
    private const int MarkLength = 16;

    /// <summary>Largest entry that is read.</summary>
    private const int MaximumEntry = 64 * 1024 * 1024;

    /// <summary>Bits in each byte of a number.</summary>
    private const int NumberBits = 7;

    /// <summary>Bits of the largest number.</summary>
    private const int LargestShift = 63;

    /// <summary>Gets the first bytes of every file.</summary>
    private static ReadOnlySpan<byte> Magic => "Obj\u0001"u8;

    /// <summary>Reads the header.</summary>
    /// <param name="stream">File, at its beginning.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The header.</returns>
    /// <exception cref="InvalidDataException">The file is not an Avro file or is damaged.</exception>
    internal static async Task<AvroHeader> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var magic = new byte[Magic.Length];
        if (await stream.ReadAtLeastAsync(magic, magic.Length, false, cancellationToken).ConfigureAwait(false) != magic.Length || !magic.AsSpan().SequenceEqual(Magic))
        {
            throw new InvalidDataException("The file is not an Avro file.");
        }

        var metadata = new List<(string Name, byte[] Value)>();
        var (schema, codec) = (string.Empty, "null");
        while (await NumberAsync(stream, cancellationToken).ConfigureAwait(false) is not 0 and var count)
        {
            if (count < 0)
            {
                // A negative count is followed by the size of the entries.
                _ = await NumberAsync(stream, cancellationToken).ConfigureAwait(false);
            }

            for (var index = Math.Abs(count); index > 0; index--)
            {
                var name = Encoding.UTF8.GetString(await BytesAsync(stream, cancellationToken).ConfigureAwait(false));
                var value = await BytesAsync(stream, cancellationToken).ConfigureAwait(false);
                switch (name)
                {
                    case "avro.schema":
                    {
                        schema = Encoding.UTF8.GetString(value);
                        break;
                    }

                    case "avro.codec":
                    {
                        codec = Encoding.UTF8.GetString(value);
                        break;
                    }

                    default:
                    {
                        metadata.Add((name, value));
                        break;
                    }
                }
            }
        }

        return new(schema, codec, metadata, stream.Position + MarkLength);
    }

    /// <summary>Reads the number of rows and the size of every block without reading the rows.</summary>
    /// <param name="stream">Seekable file.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows and bytes of each block.</returns>
    /// <exception cref="InvalidDataException">The file is damaged.</exception>
    internal async IAsyncEnumerable<(long Rows, long Bytes)> BlocksAsync(
        Stream stream,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        stream.Position = End;
        while (stream.Position < stream.Length)
        {
            var rows = await NumberAsync(stream, cancellationToken).ConfigureAwait(false);
            var bytes = await NumberAsync(stream, cancellationToken).ConfigureAwait(false);
            if (rows < 0 || bytes < 0 || bytes > stream.Length - stream.Position)
            {
                throw new InvalidDataException("The file ends in the middle of a block.");
            }

            stream.Position += bytes + MarkLength;
            yield return (rows, bytes);
        }
    }

    /// <summary>Reads a number of variable length.</summary>
    /// <param name="stream">File.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The number.</returns>
    /// <exception cref="InvalidDataException">The number is cut off or too long.</exception>
    private static async ValueTask<long> NumberAsync(Stream stream, CancellationToken cancellationToken)
    {
        const byte more = 0x80;
        var buffer = new byte[1];
        ulong value = 0;
        for (var shift = 0; shift <= LargestShift; shift += NumberBits)
        {
            if (await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) == 0)
            {
                throw new InvalidDataException("The file ends in the middle of a number.");
            }

            value |= (ulong)(buffer[0] & ~more) << shift;
            if ((buffer[0] & more) == 0)
            {
                return (long)(value >> 1) ^ -(long)(value & 1);
            }
        }

        throw new InvalidDataException("The file contains a number that is too long.");
    }

    /// <summary>Reads bytes after their length.</summary>
    /// <param name="stream">File.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="InvalidDataException">The length is not valid.</exception>
    private static async ValueTask<byte[]> BytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        var length = await NumberAsync(stream, cancellationToken).ConfigureAwait(false);
        if (length is < 0 or > MaximumEntry || (stream.CanSeek && length > stream.Length - stream.Position))
        {
            throw new InvalidDataException("The header of the file is damaged.");
        }

        var bytes = new byte[length];
        await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        return bytes;
    }
}

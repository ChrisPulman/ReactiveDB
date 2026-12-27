// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;

namespace ReactiveDB;

/// <summary>Reads bounded whole-file rows from an already authorized open handle.</summary>
internal static class SqlWholeFile
{
    /// <summary>Strict decoding preserves a UTF-8 byte order mark as a character.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Reads content and metadata without taking ownership of the file stream.</summary>
    /// <param name="stream">Already opened input handle.</param>
    /// <param name="filename">Portable relative filename exposed to SQL.</param>
    /// <param name="text">Whether to decode strict UTF-8 rather than retain bytes.</param>
    /// <param name="maxBytes">Maximum file length in bytes.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Filename, content, byte length, and UTC modification timestamp.</returns>
    /// <exception cref="InvalidDataException">The input exceeds the limit or changes length while reading.</exception>
    /// <exception cref="DecoderFallbackException">Text is not valid UTF-8.</exception>
    internal static async ValueTask<object?[]> ReadAsync(Stream stream, string filename, bool text, int maxBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var length = stream.Length;
        if (length > maxBytes)
        {
            throw new InvalidDataException("Whole-file input exceeds the configured byte limit.");
        }

        DateTimeOffset? modified = stream is FileStream file ? new DateTimeOffset(File.GetLastWriteTimeUtc(file.SafeFileHandle)) : null;
        stream.Position = 0;
        var count = checked((int)length);
        var bytes = text ? ArrayPool<byte>.Shared.Rent(Math.Max(1, count)) : new byte[count];
        try
        {
            await stream.ReadExactlyAsync(bytes.AsMemory(0, count), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (stream.Length != length)
            {
                throw new InvalidDataException("Whole-file input changed length while reading.");
            }

            object content = text ? Utf8.GetString(bytes, 0, count) : new Blob(bytes);
            token.ThrowIfCancellationRequested();
            return [filename, content, length, modified];
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException("Whole-file input changed length while reading.", exception);
        }
        finally
        {
            if (text)
            {
                ArrayPool<byte>.Shared.Return(bytes, clearArray: true);
            }
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;
using System.Text.Unicode;

namespace ReactiveDB;

/// <summary>Decodes strict UTF-8 text and names the first invalid byte after it has delivered all preceding text.</summary>
/// <param name="stream">Input, left open.</param>
/// <param name="detect">Whether a UTF-16 or UTF-32 byte order mark selects that encoding.</param>
/// <remarks>Only the asynchronous block read is supported.</remarks>
internal sealed class Utf8TextReader(Stream stream, bool detect) : TextReader
{
    /// <summary>Bytes requested by one read.</summary>
    private const int BufferSize = 4096;

    /// <summary>Longest byte order mark.</summary>
    private const int MarkLength = 4;

    /// <summary>Undecoded input.</summary>
    private readonly byte[] _bytes = new byte[BufferSize];

    /// <summary>Decoded text. A byte never yields more than one character, apart from two pending ones of a stateful decoder.</summary>
    private readonly char[] _text = new char[BufferSize + 2];

    /// <summary>Decoder of a detected encoding, or null for UTF-8.</summary>
    private Decoder? _decoder;

    /// <summary>Bytes kept from the previous read because their character is incomplete.</summary>
    private int _held;

    /// <summary>Next character to deliver.</summary>
    private int _next;

    /// <summary>End of the decoded characters.</summary>
    private int _count;

    /// <summary>Offset of the first undecoded byte in the input.</summary>
    private long _offset;

    /// <summary>Whether the byte order mark was examined.</summary>
    private bool _started;

    /// <summary>Whether the input ended.</summary>
    private bool _ended;

    /// <summary>Whether the byte at the current offset is invalid.</summary>
    private bool _invalid;

    /// <inheritdoc/>
    /// <exception cref="DecoderFallbackException">The next byte is not valid UTF-8.</exception>
    public override async ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
    {
        while (_next == _count)
        {
            if (_invalid)
            {
                throw new DecoderFallbackException(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Invalid UTF-8 (byte offset {_offset})"));
            }

            if (_ended)
            {
                return 0;
            }

            await FillAsync(cancellationToken).ConfigureAwait(false);
        }

        var length = Math.Min(buffer.Length, _count - _next);
        _text.AsMemory(_next, length).CopyTo(buffer);
        _next += length;
        return length;
    }

    /// <summary>Reads and decodes the next block.</summary>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Completion.</returns>
    private async ValueTask FillAsync(CancellationToken token)
    {
        var total = _held;
        var start = 0;
        if (_started)
        {
            var read = await stream.ReadAsync(_bytes.AsMemory(_held), token).ConfigureAwait(false);
            _ended = read == 0;
            total += read;
        }
        else
        {
            _started = true;
            total = await stream.ReadAtLeastAsync(_bytes, MarkLength, false, token).ConfigureAwait(false);
            start = SkipMark(_bytes.AsSpan(0, total));
            _offset = start;
        }

        _next = 0;
        if (_decoder is not null)
        {
            _count = _decoder.GetChars(_bytes, start, total - start, _text, 0, _ended);
            return;
        }

        var status = Utf8.ToUtf16(_bytes.AsSpan(start, total - start), _text, out var consumed, out _count, false, _ended);
        _invalid = status == OperationStatus.InvalidData;
        _offset += consumed;
        _held = total - start - consumed;
        _bytes.AsSpan(start + consumed, _held).CopyTo(_bytes);
    }

    /// <summary>Selects the decoder and skips the byte order mark.</summary>
    /// <param name="input">First bytes.</param>
    /// <returns>Length of the byte order mark.</returns>
    private int SkipMark(ReadOnlySpan<byte> input)
    {
        if (input.StartsWith("\uFEFF"u8))
        {
            return "\uFEFF"u8.Length;
        }

        if (!detect)
        {
            return 0;
        }

        // The mark of little-endian UTF-16 is also the start of the one of UTF-32, so the longer marks come first.
        foreach (var encoding in (ReadOnlySpan<Encoding>)[Encoding.UTF32, new UTF32Encoding(true, true), Encoding.Unicode, Encoding.BigEndianUnicode])
        {
            if (!input.StartsWith(encoding.Preamble))
            {
                continue;
            }

            _decoder = encoding.GetDecoder();
            return encoding.Preamble.Length;
        }

        return 0;
    }
}

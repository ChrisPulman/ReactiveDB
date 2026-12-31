// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Unicode;

namespace ReactiveDB;

/// <summary>Bounds each streamed JSON value independently of the input length.</summary>
/// <param name="limit">Maximum buffered bytes.</param>
/// <param name="newlineDelimited">Whether lines frame records.</param>
/// <param name="maximumDepth">Parser nesting bound, including raw values.</param>
internal sealed class JsonObjectStream(int limit, bool newlineDelimited, int maximumDepth = 64)
{
    /// <summary>Bounded input read buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>UTF-8 byte order mark length.</summary>
    private const int ByteOrderMarkLength = 3;

    /// <summary>Array initial value state.</summary>
    private const int BeforeValue = 1;

    /// <summary>Array separator state.</summary>
    private const int AfterValue = 2;

    /// <summary>Finished array state.</summary>
    private const int Finished = 3;

    /// <summary>Array value after comma state.</summary>
    private const int AfterComma = 4;

    /// <summary>Buffered value bytes.</summary>
    private readonly List<byte> _bytes = [];

    /// <summary>One-based logical record.</summary>
    private long _record = 1;

    /// <summary>One-based physical line.</summary>
    private long _line = 1;

    /// <summary>Position of the current byte in the input.</summary>
    private long _position;

    /// <summary>Position of the first buffered byte in the input.</summary>
    private long _start;

    /// <summary>Whether the first nonwhitespace byte has been read.</summary>
    private bool _started;

    /// <summary>Array framing state: zero outside, one before a value, two after a value, three finished, four after a comma.</summary>
    private int _framing;

    /// <summary>Current container nesting depth.</summary>
    private int _depth;

    /// <summary>Whether the scanner is inside a quoted string.</summary>
    private bool _quoted;

    /// <summary>Possible first byte of a CRLF delimiter, excluded from the payload limit.</summary>
    private bool _pendingReturn;

    /// <summary>Whether the next string byte is escaped.</summary>
    private bool _escaped;

    /// <summary>Gets the physical end line of the latest value.</summary>
    internal long LastLine { get; private set; }

    /// <summary>Gets or initializes a safe identity for COPY diagnostics.</summary>
    internal string File { get; init; } = string.Empty;

    /// <summary>Reads values while preserving ownership of the stream.</summary>
    /// <param name="stream">Input stream.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Validated JSON text values.</returns>
    /// <exception cref="JsonException">Invalid array framing.</exception>
    /// <remarks>One leading UTF-8 byte order mark is skipped. Any later byte order mark or invalid UTF-8 fails validation.</remarks>
    internal async IAsyncEnumerable<string> Read(Stream stream, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var input = new byte[BufferSize];
        var count = await stream.ReadAtLeastAsync(input, ByteOrderMarkLength, false, cancellationToken).ConfigureAwait(false);
        var start = SkipByteOrderMark(input, count);
        _position = start;
        while (count != 0)
        {
            for (var index = start; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var value = ReadValue(input[index]);
                _position++;
                LastLine = _line;
                if (input[index] == '\n')
                {
                    _line++;
                }

                if (value is null)
                {
                    continue;
                }

                _record++;
                yield return value;
            }

            start = 0;
            count = await stream.ReadAsync(input, cancellationToken).ConfigureAwait(false);
        }

        var final = ReadValue(null);
        if (final is not null)
        {
            LastLine = _line;
            _record++;
            yield return final;
        }

        if (_framing is BeforeValue or AfterValue or AfterComma)
        {
            var failure = new JsonException("Unterminated JSON array.");
            Describe(failure);
            throw failure;
        }
    }

    /// <summary>Gets the offset after one leading UTF-8 byte order mark, which the encoding permits before the first value.</summary>
    /// <param name="input">The first buffered bytes.</param>
    /// <param name="count">The number of buffered bytes.</param>
    /// <returns>The first byte to scan.</returns>
    private static int SkipByteOrderMark(byte[] input, int count) =>
        input.AsSpan(0, count).StartsWith("\uFEFF"u8) ? ByteOrderMarkLength : 0;

    /// <summary>Consumes one byte and recognizes record boundaries.</summary>
    /// <param name="value">Next byte.</param>
    /// <returns>A complete value or null.</returns>
    /// <exception cref="JsonException">Invalid or oversized input.</exception>
    private string? Accept(byte value)
    {
        if (newlineDelimited)
        {
            return AcceptLine(value);
        }

        if (_bytes.Count == 0 && ConsumeFrame(value))
        {
            return null;
        }

        // A delimiter terminates a scalar before the array framing consumes it.
        if (IsScalarDelimiter(value))
        {
            var scalar = Parse();
            _ = Accept(value);
            return scalar;
        }

        Append(value);
        return CompletesValue(value) ? Parse() : null;
    }

    /// <summary>Consumes one byte of a newline-delimited record.</summary>
    /// <param name="value">Next byte.</param>
    /// <returns>A complete line or null.</returns>
    /// <exception cref="JsonException">Empty JSON line.</exception>
    private string? AcceptLine(byte value)
    {
        if (value == '\n')
        {
            _pendingReturn = false;
            return Parse() ?? throw new JsonException("Empty JSON line.");
        }

        FlushReturn();
        if (value == '\r')
        {
            _pendingReturn = true;
        }
        else
        {
            Append(value);
        }

        return null;
    }

    /// <summary>Preserves a carriage return that was not followed by a line feed.</summary>
    private void FlushReturn()
    {
        if (!_pendingReturn)
        {
            return;
        }

        _pendingReturn = false;
        Append((byte)'\r');
        _start = Math.Min(_start, _position - 1);
    }

    /// <summary>Captures framing and decoding errors before the scanner advances.</summary>
    /// <param name="value">Input byte or end of stream.</param>
    /// <returns>A complete value when available.</returns>
    private string? ReadValue(byte? value)
    {
        try
        {
            if (value.HasValue)
            {
                return Accept(value.Value);
            }

            FlushReturn();
            return Parse();
        }
        catch (JsonException exception)
        {
            Describe(exception);
            throw;
        }
    }

    /// <summary>Records the scanner position without retaining the document.</summary>
    /// <param name="exception">Original failure.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Describe(JsonException exception) =>
        new FileDiagnostic("JSON_STRUCTURE", File, _record, _line, exception.Path ?? "$", _position).Attach(exception);

    /// <summary>Appends a byte within the record limit.</summary>
    /// <param name="value">Next byte.</param>
    /// <exception cref="JsonException">The record exceeds its limit.</exception>
    private void Append(byte value)
    {
        if (_bytes.Count == limit)
        {
            throw new JsonException("JSON value exceeds the configured byte limit.");
        }

        if (_bytes.Count == 0)
        {
            _start = _position;
        }

        _bytes.Add(value);
    }

    /// <summary>Tracks lexical boundaries without reparsing buffered prefixes.</summary>
    /// <param name="value">Next byte.</param>
    /// <returns>Whether a string or container has completed.</returns>
    private bool CompletesValue(byte value) => _quoted ? CompletesString(value) : CompletesContainer(value);

    /// <summary>Tracks container boundaries outside quoted strings.</summary>
    /// <param name="value">Next byte.</param>
    /// <returns>Whether a container has completed.</returns>
    private bool CompletesContainer(byte value)
    {
        switch (value)
        {
            case (byte)'"':
            {
                _quoted = true;
                break;
            }

            case (byte)'{' or (byte)'[':
            {
                _depth++;
                break;
            }

            case (byte)'}' or (byte)']':
            {
                _depth--;
                return _depth <= 0;
            }
        }

        return false;
    }

    /// <summary>Tracks escaped string bytes across read buffers.</summary>
    /// <param name="value">Next byte.</param>
    /// <returns>Whether a top-level string has completed.</returns>
    private bool CompletesString(byte value)
    {
        if (_escaped)
        {
            _escaped = false;
            return false;
        }

        if (value == '\\')
        {
            _escaped = true;
            return false;
        }

        if (value != '"')
        {
            return false;
        }

        _quoted = false;
        return _depth == 0;
    }

    /// <summary>Recognizes a delimiter following a buffered scalar.</summary>
    /// <param name="value">Next byte.</param>
    /// <returns>Whether the buffered scalar must finish.</returns>
    private bool IsScalarDelimiter(byte value) =>
        _bytes.Count != 0 && _bytes[0] is not ((byte)'{' or (byte)'[' or (byte)'"')
        && (value is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' || IsArrayDelimiter(value));

    /// <summary>Recognizes an array delimiter before a scalar completes.</summary>
    /// <param name="value">Next byte.</param>
    /// <returns>Whether the byte terminates an array element.</returns>
    private bool IsArrayDelimiter(byte value) => _framing is BeforeValue or AfterComma && value is (byte)',' or (byte)']';

    /// <summary>Consumes structural framing outside each value.</summary>
    /// <param name="value">Next byte.</param>
    /// <returns>Whether framing consumed the byte.</returns>
    /// <exception cref="JsonException">Invalid array framing.</exception>
    private bool ConsumeFrame(byte value)
    {
        if (value is (byte)' ' or (byte)'\r' or (byte)'\n' or (byte)'\t')
        {
            return true;
        }

        if (!_started)
        {
            _started = true;
            if (value == '[')
            {
                _framing = BeforeValue;
                return true;
            }
        }

        return ConsumeArrayFrame(value);
    }

    /// <summary>Consumes array delimiters.</summary>
    /// <param name="value">Next byte.</param>
    /// <returns>Whether consumed.</returns>
    /// <exception cref="JsonException">Invalid delimiters.</exception>
    private bool ConsumeArrayFrame(byte value)
    {
        if (_framing == Finished)
        {
            throw new JsonException("Unexpected content after JSON array.");
        }

        if (_framing == AfterValue)
        {
            _framing = value switch
            {
                (byte)',' => AfterComma,
                (byte)']' => Finished,
                _ => throw new JsonException("Expected array separator."),
            };
            return true;
        }

        if (_framing == BeforeValue && value == ']')
        {
            _framing = Finished;
            return true;
        }

        return false;
    }

    /// <summary>Decodes strict UTF-8.</summary>
    /// <param name="value">One JSON value.</param>
    /// <returns>Text of the value.</returns>
    /// <exception cref="JsonException">A byte is not valid UTF-8.</exception>
    private string Decode(ReadOnlySpan<byte> value)
    {
        var buffer = ArrayPool<char>.Shared.Rent(value.Length);
        try
        {
            return Utf8.ToUtf16(value, buffer, out var valid, out var length, false) == OperationStatus.Done
                ? new(buffer, 0, length)
                : throw new JsonException(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Invalid UTF-8 in JSON value (byte offset {_start + valid})."));
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /// <summary>Attempts a bounded JSON parse.</summary>
    /// <returns>Validated text or null for empty input.</returns>
    /// <exception cref="JsonException">Malformed JSON or UTF-8.</exception>
    private string? Parse()
    {
        if (_bytes.Count == 0)
        {
            return null;
        }

        var value = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_bytes);
        JsonSurrogates.Validate(value, _start, maximumDepth);
        var text = Decode(value);
        _bytes.Clear();
        if (_framing is BeforeValue or AfterComma)
        {
            _framing = AfterValue;
        }

        return text;
    }
}

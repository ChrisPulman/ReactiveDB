// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Bounds each streamed JSON value independently of the input length.</summary>
/// <param name="limit">Maximum buffered bytes.</param>
/// <param name="newlineDelimited">Whether lines frame records.</param>
internal sealed class JsonObjectStream(int limit, bool newlineDelimited)
{
    /// <summary>Array initial value state.</summary>
    private const int BeforeValue = 1;

    /// <summary>Array separator state.</summary>
    private const int AfterValue = 2;

    /// <summary>Finished array state.</summary>
    private const int Finished = 3;

    /// <summary>Array value after comma state.</summary>
    private const int AfterComma = 4;

    /// <summary>Strict UTF-8 decoding rejects malformed scalar encodings.</summary>
    private static readonly System.Text.UTF8Encoding Utf8 = new(false, true);

    /// <summary>Buffered value bytes.</summary>
    private readonly List<byte> _bytes = [];

    /// <summary>Whether the first nonwhitespace byte has been read.</summary>
    private bool _started;

    /// <summary>Array framing state: zero outside, one before a value, two after a value, three finished, four after a comma.</summary>
    private int _framing;

    /// <summary>Reads values while preserving ownership of the stream.</summary>
    /// <param name="stream">Input stream.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Validated JSON text values.</returns>
    /// <exception cref="JsonException">Invalid array framing.</exception>
    internal async IAsyncEnumerable<string> Read(Stream stream, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var input = new byte[1];
        while (await stream.ReadAsync(input, cancellationToken).ConfigureAwait(false) != 0)
        {
            var value = Accept(input[0]);
            if (value is not null)
            {
                yield return value;
            }
        }

        var final = Parse(true);
        if (final is not null)
        {
            yield return final;
        }

        if (_framing is BeforeValue or AfterValue or AfterComma)
        {
            throw new JsonException("Unterminated JSON array.");
        }
    }

    /// <summary>Consumes one byte and recognizes record boundaries.</summary>
    /// <param name="value">Next byte.</param>
    /// <returns>A complete value or null.</returns>
    /// <exception cref="JsonException">Invalid or oversized input.</exception>
    private string? Accept(byte value)
    {
        if (newlineDelimited)
        {
            if (value == '\n')
            {
                return Parse(true) ?? throw new JsonException("Empty JSON line.");
            }
        }
        else if (_bytes.Count == 0 && ConsumeFrame(value))
        {
            return null;
        }

        // A delimiter terminates a scalar before the array framing consumes it.
        if (!newlineDelimited && IsScalarDelimiter(value))
        {
            var scalar = Parse(true);
            _ = Accept(value);
            return scalar;
        }

        if (_bytes.Count == limit)
        {
            throw new JsonException("JSON value exceeds the configured byte limit.");
        }

        _bytes.Add(value);
        return newlineDelimited ? null : Parse(false);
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

    /// <summary>Attempts a bounded JSON parse.</summary>
    /// <param name="final">Whether the record boundary is known.</param>
    /// <returns>Validated text or null for incomplete input.</returns>
    /// <exception cref="JsonException">Malformed JSON or UTF-8.</exception>
    private string? Parse(bool final)
    {
        if (_bytes.Count == 0)
        {
            return null;
        }

        var reader = new Utf8JsonReader(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_bytes), final, default);
        if (!JsonDocument.TryParseValue(ref reader, out var document))
        {
            return null;
        }

        using (document)
        {
            if (final)
            {
                _ = reader.Read();
            }

            string text;
            try
            {
                text = Utf8.GetString(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_bytes));
            }
            catch (System.Text.DecoderFallbackException error)
            {
                throw new JsonException("Invalid UTF-8 in JSON value.", error);
            }

            _bytes.Clear();
            if (_framing is BeforeValue or AfterComma)
            {
                _framing = AfterValue;
            }

            return text;
        }
    }
}

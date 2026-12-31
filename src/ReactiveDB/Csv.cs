// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

    /// <summary>Streams comma-delimited rows. Unquoted empty fields represent null and quoted empty fields represent empty text.</summary>
public static partial class Csv
{
    /// <summary>Requested input buffer size in characters.</summary>
    private const int BufferSize = 4096;

    /// <summary>Reads CSV records without closing the supplied reader. The first row is returned as data.</summary>
    /// <param name="reader">CSV input.</param>
    /// <param name="cancellationToken">Cancels reads and parsing.</param>
    /// <returns>Records in input order.</returns>
    /// <exception cref="FormatException">Malformed quoting detected during enumeration.</exception>
    public static IAsyncEnumerable<string?[]> ReadAsync(TextReader reader, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return ReadAsync(reader, CsvOptions.Default, cancellationToken);
    }

    /// <summary>Reads records using the supplied dialect.</summary>
    /// <param name="reader">CSV input.</param>
    /// <param name="options">Delimiter, quote and escape configuration.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>Records in input order.</returns>
    /// <exception cref="FormatException">Malformed quoting detected during enumeration.</exception>
    public static IAsyncEnumerable<string?[]> ReadAsync(TextReader reader, CsvOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(options);
        return ParseAsync(reader, options, cancellationToken);
    }

    /// <summary>Writes minimally quoted CSV records, leaving the destination open.</summary>
    /// <param name="rows">Input records.</param>
    /// <param name="writer">Destination text stream.</param>
    /// <param name="cancellationToken">Cancels enumeration, formatting and output.</param>
    /// <returns>The number of records written.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteAsync(IAsyncEnumerable<string?[]> rows, TextWriter writer, CancellationToken cancellationToken) =>
        WriteAsync(rows, writer, CsvOptions.Default, cancellationToken);

    /// <summary>Writes records using the supplied dialect.</summary>
    /// <param name="rows">Input records.</param>
    /// <param name="writer">Destination stream.</param>
    /// <param name="options">Delimiter, quote and escape configuration.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>Number of records written.</returns>
    public static async ValueTask<long> WriteAsync(IAsyncEnumerable<string?[]> rows, TextWriter writer, CsvOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(writer);
        cancellationToken.ThrowIfCancellationRequested();
        var buffer = new StringBuilder();
        long written = 0;
        await using var cursor = rows.GetAsyncEnumerator(cancellationToken);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Format(cursor.Current, buffer, options, cancellationToken);
            await writer.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            written++;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return written;
    }

    /// <summary>Reads CSV records without closing the supplied reader. The first row is returned as data.</summary>
    /// <param name="reader">CSV input.</param>
    /// <param name="options">Delimiter and quote configuration.</param>
    /// <param name="cancellationToken">Cancels reads and parsing.</param>
    /// <param name="position">Optional parser for tracking SQL record positions.</param>
    /// <returns>Records in input order.</returns>
    internal static async IAsyncEnumerable<string?[]> ParseAsync(TextReader reader, CsvOptions options, [EnumeratorCancellation] CancellationToken cancellationToken, Parser? position = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parser = position ?? new Parser(options);
        var buffer = ArrayPool<char>.Shared.Rent(BufferSize);
        try
        {
            int count;
            while ((count = await ReadTextAsync(reader, buffer.AsMemory(0, BufferSize), parser, cancellationToken).ConfigureAwait(false)) != 0)
            {
                for (var index = 0; index < count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (parser.Push(buffer[index]) is { } row)
                    {
                        yield return row;
                    }
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (parser.Finish() is { } last)
            {
                yield return last;
            }
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer, clearArray: true);
        }
    }

    /// <summary>Reads the next text and reports input that the encoding does not allow as malformed CSV.</summary>
    /// <param name="reader">CSV input.</param>
    /// <param name="buffer">Destination.</param>
    /// <param name="parser">Current position.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Number of characters.</returns>
    private static async ValueTask<int> ReadTextAsync(TextReader reader, Memory<char> buffer, Parser parser, CancellationToken cancellationToken)
    {
        try
        {
            return await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (DecoderFallbackException error)
        {
            throw parser.Malformed(error.Message.TrimEnd('.'), error);
        }
    }

    /// <summary>Encodes a record with escaped syntax characters and a portable line terminator.</summary>
    /// <param name="row">Values to encode.</param>
    /// <param name="buffer">Reused line buffer.</param>
    /// <param name="options">Delimiter and quote configuration.</param>
    /// <param name="cancellationToken">Cancellation request.</param>
    /// <exception cref="ArgumentException">A record has no columns.</exception>
    private static void Format(string?[] row, StringBuilder buffer, CsvOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Length == 0)
        {
            throw new ArgumentException("A CSV record needs at least one field.", nameof(row));
        }

        _ = buffer.Clear();
        for (var index = 0; index < row.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (index > 0)
            {
                _ = buffer.Append(options.Delimiter);
            }

            if (row[index] is { } value)
            {
                AppendField(value, buffer, options, cancellationToken);
            }
            else
            {
                _ = buffer.Append(options.NullString);
            }
        }

        _ = buffer.Append(options.NewLine);
    }

    /// <summary>Quotes text containing delimiters and distinguishes empty strings from nulls.</summary>
    /// <param name="value">Non-null field.</param>
    /// <param name="buffer">Destination.</param>
    /// <param name="options">Delimiter and quote configuration.</param>
    /// <param name="cancellationToken">Cancellation request.</param>
    private static void AppendField(string value, StringBuilder buffer, CsvOptions options, CancellationToken cancellationToken)
    {
        if (!options.ForceQuote && !value.Equals(options.NullString, StringComparison.Ordinal) && !NeedsQuotes(value, options, cancellationToken))
        {
            for (var offset = 0; offset < value.Length; offset += BufferSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _ = buffer.Append(value.AsSpan(offset, Math.Min(BufferSize, value.Length - offset)));
            }

            return;
        }

        _ = buffer.Append(options.Quote);
        foreach (var character in value)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (character == options.Quote || character == options.Escape)
            {
                _ = buffer.Append(options.Escape);
            }

            _ = buffer.Append(character);
        }

        _ = buffer.Append(options.Quote);
    }

    /// <summary>Checks bounded spans so scanning large plain fields remains cancellable.</summary>
    /// <param name="value">Field text.</param>
    /// <param name="options">Delimiter and quote configuration.</param>
    /// <param name="cancellationToken">Cancellation request.</param>
    /// <returns>Whether a delimiter or quote requires quoting.</returns>
    private static bool NeedsQuotes(string value, CsvOptions options, CancellationToken cancellationToken)
    {
        for (var offset = 0; offset < value.Length; offset += BufferSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (value.AsSpan(offset, Math.Min(BufferSize, value.Length - offset)).ContainsAny([options.Delimiter, options.Quote, '\r', '\n']))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Maintains quoting and line state across input buffers.</summary>
    /// <param name="options">CSV dialect.</param>
    internal sealed class Parser(CsvOptions options)
    {
        /// <summary>Columns in the unfinished record.</summary>
        private readonly List<string?> _fields = [];

        /// <summary>Characters in the current field.</summary>
        private readonly StringBuilder _text = new();

        /// <summary>Whether a quoted field is open.</summary>
        private bool _quoted;

        /// <summary>Whether a distinct escape is awaiting its quoted character.</summary>
        private bool _escaped;

        /// <summary>Whether the previous quote could have closed a field.</summary>
        private bool _closed;

        /// <summary>Whether the previous line ending may continue with LF.</summary>
        private bool _afterReturn;

        /// <summary>Whether the rest of the line is a comment.</summary>
        private bool _commented;

        /// <summary>One-based record number for malformed input diagnostics.</summary>
        private long _record = 1;

        /// <summary>Characters consumed since the preceding logical record boundary.</summary>
        private long _recordCharacters;

        /// <summary>Physical line of the next character.</summary>
        private long _line = 1;

        /// <summary>Whether a carriage return already advanced the line.</summary>
        private bool _previousReturn;

        /// <summary>Gets the number of completed logical records.</summary>
        internal long Completed => _record - 1;

        /// <summary>Gets the line of the last character consumed.</summary>
        internal long LastLine { get; private set; } = 1;

        /// <summary>Gets or initializes the safe file identity.</summary>
        internal string File { get; init; } = string.Empty;

        /// <summary>Gets the number of completed fields that were quoted.</summary>
        internal int QuotedFields { get; private set; }

        /// <summary>Consumes one character.</summary>
        /// <param name="character">Next input.</param>
        /// <returns>A complete record or null.</returns>
        internal string?[]? Push(char character)
        {
            TrackLine(character);
            if (_afterReturn)
            {
                _afterReturn = false;
                if (character == '\n')
                {
                    return null;
                }
            }

            CountCharacter();

            if (_quoted)
            {
                if (_escaped)
                {
                    if (character != options.Quote && character != options.Escape)
                    {
                        throw Malformed("Invalid CSV escape");
                    }

                    _ = _text.Append(character);
                    _escaped = false;
                }
                else if (character == options.Escape && options.Escape != options.Quote)
                {
                    _escaped = true;
                }
                else if (character == options.Quote)
                {
                    _quoted = false;
                    _closed = true;
                }
                else
                {
                    _ = _text.Append(character);
                }

                return null;
            }

            return Outside(character);
        }

        /// <summary>Checks field termination at end of input.</summary>
        /// <returns>The last record if the stream ended between line terminators.</returns>
        /// <exception cref="FormatException">An open quoted field reached the end of input.</exception>
        internal string?[]? Finish()
        {
            if (_quoted)
            {
                throw Malformed("Unterminated CSV quote");
            }

            return _fields.Count > 0 || _closed || _text.Length > 0 ? Complete() : null;
        }

        /// <summary>Identifies the logical record and field containing malformed data.</summary>
        /// <param name="reason">Description of the malformed text.</param>
        /// <param name="error">Decoding error, or null for invalid quoting.</param>
        /// <returns>A format exception with one-based record and field numbers.</returns>
        internal FormatException Malformed(string reason, Exception? error = null)
        {
            var failure = new FormatException($"{reason} at CSV record {_record}, field {_fields.Count + 1}.", error);
            var field = (_fields.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            new FileDiagnostic(error is null ? "CSV_STRUCTURE" : "CSV_ENCODING", File, _record, _line, field).Attach(failure);
            return failure;
        }

        /// <summary>Checks a record's decoded size before retaining its next character.</summary>
        /// <exception cref="IOException">The record exceeds its configured bound.</exception>
        private void CountCharacter()
        {
            _recordCharacters++;
            if (_recordCharacters > options.MaxRecordCharacters)
            {
                throw new IOException("CSV record character budget exceeded.");
            }
        }

        /// <summary>Counts CRLF once even across buffers and inside quotes.</summary>
        /// <param name="character">Next character.</param>
        private void TrackLine(char character)
        {
            LastLine = _line;
            if (character == '\r' || (character == '\n' && !_previousReturn))
            {
                _line++;
            }

            _previousReturn = character == '\r';
        }

        /// <summary>Handles separators, escaped quotes and plain text.</summary>
        /// <param name="character">Next character.</param>
        /// <returns>A row at a line ending.</returns>
        /// <exception cref="FormatException">Unexpected text or quote in a field.</exception>
        private string?[]? Outside(char character)
        {
            if (_commented)
            {
                return character is '\r' or '\n' ? EndComment(character) : null;
            }

            switch (character)
            {
                case var delimiter when delimiter == options.Delimiter:
                {
                        Field();
                        break;
                }

                case '\r' or '\n':
                {
                        _afterReturn = character == '\r';
                        return Complete();
                }

                case var quote when quote == options.Quote:
                {
                        if (_closed)
                        {
                            if (options.Escape != options.Quote)
                            {
                                throw Malformed("Unexpected quote after a quoted CSV field");
                            }

                            _ = _text.Append(options.Quote);
                            _closed = false;
                        }
                        else if (_text.Length != 0)
                        {
                            throw Malformed("Unexpected quote inside an unquoted CSV field");
                        }

                        _quoted = true;
                        break;
                }

                case var comment when comment == options.Comment:
                {
                        BeginComment();
                        break;
                }

                default:
                {
                        if (_closed)
                        {
                            throw Malformed("Unexpected text after a quoted CSV field");
                        }

                        _ = _text.Append(character);
                        break;
                }
            }

            return null;
        }

        /// <summary>Starts a comment, discarding indentation when nothing else precedes it on the line.</summary>
        private void BeginComment()
        {
            _commented = true;
            if (_fields.Count == 0 && !_closed && string.IsNullOrWhiteSpace(_text.ToString()))
            {
                _ = _text.Clear();
            }
        }

        /// <summary>Ends a comment at its line terminator.</summary>
        /// <param name="terminator">CR or LF.</param>
        /// <returns>The record before the comment, or null when the line holds only a comment.</returns>
        private string?[]? EndComment(char terminator)
        {
            _commented = false;
            _afterReturn = terminator == '\r';
            var row = Finish();
            _recordCharacters = 0;
            return row;
        }

        /// <summary>Finalizes a field.</summary>
        private void Field()
        {
            var text = _text.ToString();
            QuotedFields += _closed ? 1 : 0;
            _fields.Add((!_closed || options.AllowQuotedNulls) && text.Equals(options.NullString, StringComparison.Ordinal) ? null : text);
            _ = _text.Clear();
            _closed = false;
        }

        /// <summary>Returns an independent record.</summary>
        /// <returns>All fields in the completed row.</returns>
        private string?[] Complete()
        {
            Field();
            var row = _fields.ToArray();
            _fields.Clear();
            _record++;
            _recordCharacters = 0;
            return row;
        }
    }
}

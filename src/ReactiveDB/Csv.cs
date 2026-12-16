// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Streams comma-delimited rows. Unquoted empty fields represent null and quoted empty fields represent empty text.</summary>
public static class Csv
{
    /// <summary>Requested input buffer size in characters.</summary>
    private const int BufferSize = 4096;

    /// <summary>Reads CSV records without closing the supplied reader. The first row is returned as data.</summary>
    /// <param name="reader">CSV input.</param>
    /// <param name="cancellationToken">Cancels reads and parsing.</param>
    /// <returns>Records in input order.</returns>
    public static IAsyncEnumerable<string?[]> ReadAsync(TextReader reader, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return ParseAsync(reader, cancellationToken);
    }

    /// <summary>Writes minimally quoted CSV records, leaving the destination open.</summary>
    /// <param name="rows">Input records.</param>
    /// <param name="writer">Destination text stream.</param>
    /// <param name="cancellationToken">Cancels output between records.</param>
    /// <returns>The number of records written.</returns>
    public static async ValueTask<long> WriteAsync(IAsyncEnumerable<string?[]> rows, TextWriter writer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(writer);
        var buffer = new StringBuilder();
        long written = 0;
        await using var cursor = rows.GetAsyncEnumerator(cancellationToken);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Format(cursor.Current, buffer);
            await writer.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            written++;
        }

        return written;
    }

    /// <summary>Reads CSV records without closing the supplied reader. The first row is returned as data.</summary>
    /// <param name="reader">CSV input.</param>
    /// <param name="cancellationToken">Cancels reads and parsing.</param>
    /// <returns>Records in input order.</returns>
    private static async IAsyncEnumerable<string?[]> ParseAsync(TextReader reader, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var parser = new Parser();
        var buffer = ArrayPool<char>.Shared.Rent(BufferSize);
        try
        {
            int count;
            while ((count = await reader.ReadAsync(buffer.AsMemory(0, BufferSize), cancellationToken).ConfigureAwait(false)) != 0)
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

    /// <summary>Encodes a record with escaped quotes and a portable line terminator.</summary>
    /// <param name="row">Values to encode.</param>
    /// <param name="buffer">Reused line buffer.</param>
    /// <exception cref="ArgumentException">A record has no columns.</exception>
    private static void Format(string?[] row, StringBuilder buffer)
    {
        if (row.Length == 0)
        {
            throw new ArgumentException("A CSV record needs at least one field.", nameof(row));
        }

        _ = buffer.Clear();
        for (var index = 0; index < row.Length; index++)
        {
            if (index > 0)
            {
                _ = buffer.Append(',');
            }

            if (row[index] is { } value)
            {
                AppendField(value, buffer);
            }
        }

        _ = buffer.Append('\n');
    }

    /// <summary>Quotes text containing delimiters and distinguishes empty strings from nulls.</summary>
    /// <param name="value">Non-null field.</param>
    /// <param name="buffer">Destination.</param>
    private static void AppendField(string value, StringBuilder buffer)
    {
        if (value.Length > 0 && !value.AsSpan().ContainsAny(",\"\r\n"))
        {
            _ = buffer.Append(value);
            return;
        }

        _ = buffer.Append('"');
        foreach (var character in value)
        {
            if (character == '"')
            {
                _ = buffer.Append('"');
            }

            _ = buffer.Append(character);
        }

        _ = buffer.Append('"');
    }

    /// <summary>Maintains quoting and line state across input buffers.</summary>
    private sealed class Parser
    {
        /// <summary>Columns in the unfinished record.</summary>
        private readonly List<string?> _fields = [];

        /// <summary>Characters in the current field.</summary>
        private readonly StringBuilder _text = new();

        /// <summary>Whether a quoted field is open.</summary>
        private bool _quoted;

        /// <summary>Whether the previous quote could have closed a field.</summary>
        private bool _closed;

        /// <summary>Whether the previous line ending may continue with LF.</summary>
        private bool _afterReturn;

        /// <summary>Consumes one character.</summary>
        /// <param name="character">Next input.</param>
        /// <returns>A complete record or null.</returns>
        public string?[]? Push(char character)
        {
            if (_afterReturn)
            {
                _afterReturn = false;
                if (character == '\n')
                {
                    return null;
                }
            }

            if (_quoted)
            {
                if (character == '"')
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
        public string?[]? Finish()
        {
            if (_quoted)
            {
                throw new FormatException("Unterminated CSV quote.");
            }

            return _fields.Count > 0 || _closed || _text.Length > 0 ? Complete() : null;
        }

        /// <summary>Handles separators, escaped quotes and plain text.</summary>
        /// <param name="character">Next character.</param>
        /// <returns>A row at a line ending.</returns>
        /// <exception cref="FormatException">Unexpected text or quote in a field.</exception>
        private string?[]? Outside(char character)
        {
            switch (character)
            {
                case ',':
                {
                        Field();
                        break;
                }

                case '\r' or '\n':
                {
                        _afterReturn = character == '\r';
                        return Complete();
                }

                case '"':
                {
                        if (_closed)
                        {
                            _ = _text.Append('"');
                            _closed = false;
                        }
                        else if (_text.Length != 0)
                        {
                            throw new FormatException("Unexpected quote inside an unquoted CSV field.");
                        }

                        _quoted = true;
                        break;
                }

                default:
                {
                        if (_closed)
                        {
                            throw new FormatException("Unexpected text after a quoted CSV field.");
                        }

                        _ = _text.Append(character);
                        break;
                }
            }

            return null;
        }

        /// <summary>Finalizes a field.</summary>
        private void Field()
        {
            _fields.Add(_closed || _text.Length > 0 ? _text.ToString() : null);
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
            return row;
        }
    }
}

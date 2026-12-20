// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Lexes parameter templates independently of values.</summary>
/// <param name="sql">SQL template source.</param>
internal sealed class SqlParameterLexer(string sql)
{
    /// <summary>Width of a comment delimiter.</summary>
    private const int DelimiterWidth = 2;

    /// <summary>Template with canonical string literals.</summary>
    private readonly string _sql = SqlComments.Expand(sql);

    /// <summary>Canonical statement.</summary>
    private readonly StringBuilder _output = new();

    /// <summary>Unique names in occurrence order.</summary>
    private readonly List<string> _names = [];

    /// <summary>Next source character.</summary>
    private int _offset;

    /// <summary>Parameter syntax selected by the first parameter.</summary>
    private char _mode;

    /// <summary>Gets whether parameters are named.</summary>
    internal bool Named => _mode == 'n';

    /// <summary>Copies the unique names.</summary>
    /// <returns>Owned name array.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal string[] GetNames() => _names.ToArray();

    /// <summary>Lexes and validates one transient statement.</summary>
    /// <returns>Canonical statement text.</returns>
    /// <exception cref="FormatException">Invalid template syntax.</exception>
    internal string Read()
    {
        while (_offset < _sql.Length)
        {
            ReadToken();
        }

        var result = _output.ToString();
        var text = result.AsSpan().TrimStart();
        var length = 0;
        while (length < text.Length && char.IsAsciiLetter(text[length]))
        {
            length++;
        }

        var verb = text[..length].ToString().ToUpperInvariant();
        if (verb is not ("SELECT" or "VALUES" or "INSERT" or "UPDATE" or "DELETE"))
        {
            throw new FormatException("Parameters require transient queries or data mutations.");
        }

        ValidatePositions();
        return result;
    }

    /// <summary>Classifies and validates a name.</summary>
    /// <param name="name">Source name.</param>
    /// <returns>Named or positional mode.</returns>
    /// <exception cref="FormatException">Invalid positional index.</exception>
    private static char ParameterMode(string name)
    {
        if (!char.IsAsciiDigit(name[0]))
        {
            return 'n';
        }

        if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index < 1 || name != index.ToString(CultureInfo.InvariantCulture))
        {
            throw new FormatException("Positional indexes must be canonical positive integers.");
        }

        return 'p';
    }

    /// <summary>Recognizes ASCII parameter name characters.</summary>
    /// <param name="c">Character.</param>
    /// <returns>Whether it belongs to a name.</returns>
    private static bool IsName(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    /// <summary>Reads one lexical token.</summary>
    /// <exception cref="FormatException">Multiple statements are unsupported.</exception>
    private void ReadToken()
    {
        var c = _sql[_offset];
        if (c is '\'' or '"')
        {
            ReadQuote(c);
        }
        else if (Starts("--"))
        {
            ReadLineComment();
        }
        else if (Starts("/*"))
        {
            ReadBlockComment();
        }
        else if (c is '?' or '$')
        {
            ReadParameter(c);
        }
        else if (c == ';')
        {
            throw new FormatException("Templates accept one statement without a terminator.");
        }
        else
        {
            _ = _output.Append(c);
            _offset++;
        }
    }

    /// <summary>Reads a quoted string or identifier including doubled quote escapes.</summary>
    /// <param name="quote">Quote delimiter.</param>
    /// <exception cref="FormatException">Unterminated quote.</exception>
    private void ReadQuote(char quote)
    {
        _ = _output.Append(quote);
        _offset++;
        while (_offset < _sql.Length)
        {
            var c = _sql[_offset];
            _offset++;
            _ = _output.Append(c);
            if (c != quote)
            {
                continue;
            }

            if (_offset < _sql.Length && _sql[_offset] == quote)
            {
                _ = _output.Append(quote);
                _offset++;
                continue;
            }

            return;
        }

        throw new FormatException("Unterminated SQL quote.");
    }

    /// <summary>Consumes a line comment.</summary>
    private void ReadLineComment()
    {
        while (_offset < _sql.Length && _sql[_offset] != '\n')
        {
            _offset++;
        }

        _ = _output.Append(' ');
    }

    /// <summary>Consumes nested block comments.</summary>
    /// <exception cref="FormatException">Unterminated comment.</exception>
    private void ReadBlockComment()
    {
        _offset += DelimiterWidth;
        var depth = 1;
        while (_offset < _sql.Length && depth != 0)
        {
            if (Starts("/*"))
            {
                depth++;
                _offset += DelimiterWidth;
            }
            else if (Starts("*/"))
            {
                depth--;
                _offset += DelimiterWidth;
            }
            else
            {
                _offset++;
            }
        }

        if (depth != 0)
        {
            throw new FormatException("Unterminated SQL comment.");
        }

        _ = _output.Append(' ');
    }

    /// <summary>Reads a placeholder and emits its canonical occurrence index.</summary>
    /// <param name="prefix">Parameter prefix.</param>
    /// <exception cref="FormatException">Invalid or mixed parameters.</exception>
    private void ReadParameter(char prefix)
    {
        if (_offset != 0 && IsName(_sql[_offset - 1]))
        {
            throw new FormatException("A parameter must be a separate value token.");
        }

        _offset++;
        ValidateFollowing(prefix);

        var name = prefix == '?' ? (_names.Count + 1).ToString(CultureInfo.InvariantCulture) : ReadName();
        var mode = prefix == '?' ? '?' : ParameterMode(name);
        if (_mode != default && _mode != mode)
        {
            throw new FormatException("Parameter styles cannot be mixed.");
        }

        _mode = mode;
        var index = _names.IndexOf(name);
        if (index < 0)
        {
            index = _names.Count;
            _names.Add(name);
        }

        _ = _output.Append('$').Append((index + 1).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Validates a question mark is not part of an identifier.</summary>
    /// <param name="prefix">Parameter prefix.</param>
    /// <exception cref="FormatException">An identifier adjoins the parameter.</exception>
    private void ValidateFollowing(char prefix)
    {
        if (prefix == '?' && _offset < _sql.Length && IsName(_sql[_offset]))
        {
            throw new FormatException("A parameter must be a separate value token.");
        }
    }

    /// <summary>Reads the source name following a dollar prefix.</summary>
    /// <returns>Parameter name.</returns>
    /// <exception cref="FormatException">Invalid parameter token.</exception>
    private string ReadName()
    {
        var start = _offset;
        while (_offset < _sql.Length && IsName(_sql[_offset]))
        {
            _offset++;
        }

        if (_offset == start || (_offset < _sql.Length && _sql[_offset] == '$'))
        {
            throw new FormatException("Invalid parameter token.");
        }

        return _sql[start.._offset];
    }

    /// <summary>Validates all positional indexes are present.</summary>
    /// <exception cref="FormatException">A positional index is missing.</exception>
    private void ValidatePositions()
    {
        if (_mode != 'p')
        {
            return;
        }

        for (var i = 1; i <= _names.Count; i++)
        {
            if (!_names.Contains(i.ToString(CultureInfo.InvariantCulture)))
            {
                throw new FormatException("Positional indexes must be contiguous.");
            }
        }
    }

    /// <summary>Checks the next delimiter.</summary>
    /// <param name="delimiter">Delimiter text.</param>
    /// <returns>Whether it matches.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool Starts(string delimiter) => _sql.AsSpan(_offset).StartsWith(delimiter, StringComparison.Ordinal);
}

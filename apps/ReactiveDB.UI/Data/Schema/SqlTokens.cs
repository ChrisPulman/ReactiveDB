// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Enumerates the parts of a definition, including quoted names, and skips comments.</summary>
/// <param name="sql">Source text.</param>
internal ref struct SqlTokens(ReadOnlySpan<char> sql)
{
    /// <summary>Source text.</summary>
    private readonly ReadOnlySpan<char> _sql = sql;

    /// <summary>Next unread position.</summary>
    private int _position;

    /// <summary>Whether the previous part ends an expression, after which a bracket without a space before it is an index and not a name.</summary>
    private bool _afterValue;

    /// <summary>Gets a value indicating whether the source has lists and arrays. Brackets always hold a name when it has none.</summary>
    internal bool HasLists { private get; init; } = true;

    /// <summary>Gets the current part exactly as written.</summary>
    internal readonly ReadOnlySpan<char> Current => _sql[Start.._position];

    /// <summary>Gets the kind of the current part.</summary>
    internal SqlTokenKind Kind { get; private set; }

    /// <summary>Gets the offset of the current part.</summary>
    internal int Start { get; private set; }

    /// <summary>Gets the offset after the current part.</summary>
    internal readonly int End => _position;

    /// <summary>Gets a value indicating whether only white space follows.</summary>
    internal readonly bool IsLast => _sql[_position..].IsWhiteSpace();

    /// <summary>Gets the parenthesis nesting around the current part. Both parentheses of a pair report the outer level.</summary>
    internal int Depth { get; private set; }

    /// <summary>Gets the current name without quotes.</summary>
    internal readonly string Name
    {
        get
        {
            var text = Current;
            if (Kind is not SqlTokenKind.Name || text.Length < 2)
            {
                return text.ToString();
            }

            var closing = text[^1].ToString();
            return text[1..^1].ToString().Replace(closing + closing, closing, StringComparison.Ordinal);
        }
    }

    /// <summary>Advances to the next part.</summary>
    /// <returns>Whether one was found.</returns>
    internal bool MoveNext()
    {
        if (Kind is SqlTokenKind.Symbol && _position > Start && _sql[Start] is '(')
        {
            Depth++;
        }

        var end = _position;
        SkipSpace();
        var hasSpace = _position > end;
        Start = _position;
        if (_position == _sql.Length)
        {
            return false;
        }

        Read(_sql[_position], !HasLists || !_afterValue || (hasSpace && IsNameInBrackets()));
        return true;
    }

    /// <summary>Compares the current unquoted word with a keyword.</summary>
    /// <param name="keyword">Expected keyword.</param>
    /// <returns>Whether they match without regard to case.</returns>
    internal readonly bool Is(string keyword) => Kind is SqlTokenKind.Word or SqlTokenKind.Symbol && Current.Equals(keyword, StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognizes identifier characters.</summary>
    /// <param name="character">Input character.</param>
    /// <returns>Whether it belongs to a word.</returns>
    private static bool IsWord(char character) => char.IsLetterOrDigit(character) || character is '_';

    /// <summary>Reads the part at the current position.</summary>
    /// <param name="character">Its first character.</param>
    /// <param name="startsName">Whether a bracket starts a name.</param>
    private void Read(char character, bool startsName)
    {
        (Kind, _position) = character switch
        {
            '\'' => (SqlTokenKind.Text, Closing(character)),
            '"' or '`' => (SqlTokenKind.Name, Closing(character)),
            '[' when startsName => (SqlTokenKind.Name, Closing(']')),
            '$' when DollarEnd() is var end and > 0 => (SqlTokenKind.Text, end),
            _ when IsWord(character) => (SqlTokenKind.Word, WordEnd()),
            _ => (SqlTokenKind.Symbol, _position + 1),
        };
        _afterValue = Kind is not SqlTokenKind.Symbol || character is ')' or ']';
        Depth -= character is ')' ? 1 : 0;
    }

    /// <summary>Tells a name in brackets, as in SELECT [a b], from the values of a list, as in SELECT [1, 2].</summary>
    /// <returns>Whether the brackets at the current position can hold a name.</returns>
    private readonly bool IsNameInBrackets()
    {
        if (_sql[_position] is not '[')
        {
            return false;
        }

        var text = _sql[(_position + 1)..Closing(']')].TrimEnd(']').TrimStart();
        return !text.StartsWith('\'') && !text.Contains(',') && text.ContainsAnyExceptInRange('0', '9');
    }

    /// <summary>Skips white space and comments.</summary>
    private void SkipSpace()
    {
        while (_position < _sql.Length)
        {
            var rest = _sql[_position..];
            if (char.IsWhiteSpace(rest[0]))
            {
                _position++;
            }
            else if (rest.StartsWith("--", StringComparison.Ordinal))
            {
                Skip(rest, "\n");
            }
            else if (rest.StartsWith("/*", StringComparison.Ordinal))
            {
                Skip(rest, "*/");
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>Moves beyond the end of a comment.</summary>
    /// <param name="rest">Text that starts with the comment.</param>
    /// <param name="ending">Text that ends it.</param>
    private void Skip(ReadOnlySpan<char> rest, string ending)
    {
        var end = rest[ending.Length..].IndexOf(ending, StringComparison.Ordinal);
        _position = end < 0 ? _sql.Length : _position + end + ending.Length + ending.Length;
    }

    /// <summary>Finds the end of quoted text, where a doubled quote stands for one.</summary>
    /// <param name="closing">Closing character.</param>
    /// <returns>The offset after the closing character.</returns>
    private readonly int Closing(char closing)
    {
        var position = _position + 1;
        while (true)
        {
            var end = _sql[position..].IndexOf(closing);
            if (end < 0)
            {
                return _sql.Length;
            }

            position += end + 1;
            if (position == _sql.Length || _sql[position] != closing)
            {
                return position;
            }

            position++;
        }
    }

    /// <summary>Finds the end of text delimited by dollar signs.</summary>
    /// <returns>The offset after the closing delimiter, or zero when there is none.</returns>
    private readonly int DollarEnd()
    {
        var rest = _sql[_position..];
        var tag = 1;
        while (tag < rest.Length && IsWord(rest[tag]))
        {
            tag++;
        }

        if (tag == rest.Length || rest[tag] is not '$')
        {
            return 0;
        }

        var delimiter = rest[..(tag + 1)];
        var end = rest[delimiter.Length..].IndexOf(delimiter, StringComparison.Ordinal);
        return end < 0 ? _sql.Length : _position + end + delimiter.Length + delimiter.Length;
    }

    /// <summary>Finds the end of the word at the current position.</summary>
    /// <returns>The offset after the word.</returns>
    private readonly int WordEnd()
    {
        var end = _position + 1;
        while (end < _sql.Length && (IsWord(_sql[end]) || _sql[end] is '$'))
        {
            end++;
        }

        return end;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.State.Code;

/// <summary>Divides text into tokens. A line can be read alone when the state at the end of the line before it is known.</summary>
/// <param name="syntax">Language.</param>
/// <param name="text">Complete text or some of its lines.</param>
/// <param name="state">State at the start of the text. Zero is outside of quotes and comments.</param>
internal ref struct CodeScanner(CodeSyntax syntax, ReadOnlySpan<char> text, int state = 0)
{
    /// <summary>State inside a comment. The higher bits count the open comments.</summary>
    private const int InComment = 1;

    /// <summary>State inside single quotes.</summary>
    private const int InText = 2;

    /// <summary>State inside single quotes with backslashes.</summary>
    private const int InEscapes = 3;

    /// <summary>State inside double quotes.</summary>
    private const int InName = 4;

    /// <summary>State inside double quotes that mark text with backslashes.</summary>
    private const int InDoubleText = 5;

    /// <summary>State inside backticks.</summary>
    private const int InBackticks = 6;

    /// <summary>State inside square brackets.</summary>
    private const int InBrackets = 7;

    /// <summary>State inside dollar quotes. The higher bits identify the tag.</summary>
    private const int InDollars = 8;

    /// <summary>Bits of the kind of state.</summary>
    private const int KindBits = 4;

    /// <summary>Bits that hold the kind of state.</summary>
    private const int KindMask = (1 << KindBits) - 1;

    /// <summary>Multiplier that spreads the characters of a tag.</summary>
    private const int TagFactor = 31;

    /// <summary>Characters that open or close a comment.</summary>
    private const int CommentMark = 2;

    /// <summary>Characters that form operators.</summary>
    private static readonly System.Buffers.SearchValues<char> Operators = System.Buffers.SearchValues.Create("<>=!|&+*/%^~:-#@?$\\");

    /// <summary>Letters that belong to the text after them.</summary>
    private static readonly System.Buffers.SearchValues<char> Prefixes = System.Buffers.SearchValues.Create("eEnNxXbB");

    /// <summary>Words before the name of a table with its columns.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> TableWords = NativeWords.Lookup("TABLE", "INTO", "EXISTS", "REFERENCES", "VIEW");

    /// <summary>Quoting and words of the language.</summary>
    private readonly CodeSyntax _syntax = syntax;

    /// <summary>Text to divide.</summary>
    private readonly ReadOnlySpan<char> _text = text;

    /// <summary>Next unread position.</summary>
    private int _position;

    /// <summary>Whether the previous token was a dot, so that a name follows.</summary>
    private bool _isQualified;

    /// <summary>Whether the previous token ended a value, so that an operator follows.</summary>
    private bool _isOperand;

    /// <summary>Whether the present place names a table, whose columns can follow in parentheses like the arguments of a function.</summary>
    private bool _isTable;

    /// <summary>Gets the present token.</summary>
    internal CodeToken Current { get; private set; }

    /// <summary>Gets the state after the present token.</summary>
    internal int State { get; private set; } = state;

    /// <summary>Gets the present token.</summary>
    internal readonly ReadOnlySpan<char> Span => Current.In(_text);

    /// <summary>Reads the rest of a text only for its state.</summary>
    /// <returns>The state at the end.</returns>
    internal int Finish()
    {
        var hasMore = true;
        while (hasMore)
        {
            hasMore = MoveNext();
        }

        return State;
    }

    /// <summary>Compares the present token with a word or symbol without regard to case.</summary>
    /// <param name="word">Expected word.</param>
    /// <returns>Whether they match. Quoted text never matches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal readonly bool Is(string word) => Current.Is(_text, word);

    /// <summary>Advances to the next token.</summary>
    /// <returns>Whether there is one.</returns>
    internal bool MoveNext()
    {
        if (State == 0)
        {
            SkipSpace();
        }

        var start = _position;
        if (start >= _text.Length || _syntax.Language is CodeLanguage.Plain)
        {
            return false;
        }

        if (State != 0)
        {
            var kind = KindOf(State);
            Skip();
            Current = new(start, _position - start, kind);
            _isQualified = false;
            _isOperand = EndsValue();
            return true;
        }

        var read = Read();
        Current = new(start, _position - start, read);
        if (read is CodeTokenKind.Word)
        {
            Classify();
        }

        _isQualified = Current.Length == 1 && _text[start] is '.';
        _isTable = NamesTable();
        _isOperand = EndsValue();
        return true;
    }

    /// <summary>Gets the kind of token of a state.</summary>
    /// <param name="state">State.</param>
    /// <returns>The kind.</returns>
    private static CodeTokenKind KindOf(int state) => (state & KindMask) switch
    {
        InComment => CodeTokenKind.Comment,
        InName or InBackticks or InBrackets => CodeTokenKind.Name,
        _ => CodeTokenKind.Text,
    };

    /// <summary>Measures a dollar quote such as $$ or $body$.</summary>
    /// <param name="rest">Text from the first dollar sign.</param>
    /// <returns>Its length, or zero.</returns>
    private static int TagLength(ReadOnlySpan<char> rest)
    {
        var end = 1;
        while (end < rest.Length && (char.IsLetterOrDigit(rest[end]) || rest[end] is '_') && !(end == 1 && char.IsAsciiDigit(rest[end])))
        {
            end++;
        }

        return end < rest.Length && rest[end] is '$' ? end + 1 : 0;
    }

    /// <summary>Identifies a tag by a number that fits beside the kind of state.</summary>
    /// <param name="tag">Dollar quote.</param>
    /// <returns>The number, shifted above the kind.</returns>
    private static int Hash(ReadOnlySpan<char> tag)
    {
        var hash = 0;
        foreach (var character in tag)
        {
            hash = unchecked((hash * TagFactor) + character);
        }

        return hash << KindBits;
    }

    /// <summary>Measures a number with its decimals and exponent.</summary>
    /// <param name="rest">Text from its first character.</param>
    /// <returns>Its length.</returns>
    private static int NumberLength(ReadOnlySpan<char> rest)
    {
        var isHexadecimal = rest is ['0', 'x' or 'X', ..];
        var length = 1;
        while (length < rest.Length && (char.IsLetterOrDigit(rest[length]) || rest[length] is '.' or '_' || (!isHexadecimal && IsExponentSign(rest[(length - 1)..]))))
        {
            length++;
        }

        return length;
    }

    /// <summary>Reports whether a sign belongs to an exponent.</summary>
    /// <param name="text">Text from the character before the sign.</param>
    /// <returns>Whether it follows the letter E and a digit follows it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsExponentSign(ReadOnlySpan<char> text) => text is ['e' or 'E', '+' or '-', >= '0' and <= '9', ..];

    /// <summary>Reports whether the character after a mark can start the name of a parameter.</summary>
    /// <param name="rest">Text from the mark.</param>
    /// <returns>Whether a letter follows, or a digit after a dollar sign.</returns>
    private static bool StartsName(ReadOnlySpan<char> rest) =>
        rest.Length > 1 && (char.IsLetter(rest[1]) || rest[1] is '_' || (rest[0] is '$' && char.IsAsciiDigit(rest[1])));

    /// <summary>Moves to the next visible character.</summary>
    private void SkipSpace()
    {
        while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
        {
            _position++;
        }
    }

    /// <summary>Reads one token at the present position.</summary>
    /// <returns>Its kind, before words are classified.</returns>
    private CodeTokenKind Read()
    {
        var rest = _text[_position..];
        if (Opening(rest) is not 0 and var opening)
        {
            return ReadRegion(rest, opening);
        }

        if (IsLineComment(rest))
        {
            var end = rest.IndexOf('\n');
            _position += end < 0 ? rest.Length : end;
            return CodeTokenKind.Comment;
        }

        var (length, kind) = Measure(rest);
        _position += length;
        return kind;
    }

    /// <summary>Measures a token without quotes.</summary>
    /// <param name="rest">Text from its first character.</param>
    /// <returns>The length and kind.</returns>
    private readonly (int Length, CodeTokenKind Kind) Measure(ReadOnlySpan<char> rest)
    {
        if (char.IsAsciiDigit(rest[0]) || (!_isQualified && rest is ['.', >= '0' and <= '9', ..]))
        {
            return (NumberLength(rest), CodeTokenKind.Number);
        }

        if (IsParameter(rest))
        {
            return (1 + WordLength(rest[1..]), CodeTokenKind.Parameter);
        }

        var isWord = char.IsLetter(rest[0]) || rest[0] is '_' || (_syntax.Language is CodeLanguage.SqlServer && _syntax.WordSymbols.Contains(rest[0]));
        return isWord ? (WordLength(rest), CodeTokenKind.Word) : (OperatorLength(rest), CodeTokenKind.Symbol);
    }

    /// <summary>Finds the region that starts at a place.</summary>
    /// <param name="rest">Text from that place.</param>
    /// <returns>The state inside the region, or zero.</returns>
    private readonly int Opening(ReadOnlySpan<char> rest) => rest[0] switch
    {
        '\'' => _syntax.HasBackslashes ? InEscapes : InText,
        '"' => _syntax.HasBackslashes ? InDoubleText : InName,
        '`' when _syntax.HasBackticks => InBackticks,
        '[' when _syntax.HasBrackets => InBrackets,
        '/' when rest is [_, '*', ..] => InComment | (1 << KindBits),
        '$' when _syntax.HasDollarQuotes && TagLength(rest) is > 0 and var length => InDollars | Hash(rest[..length]),
        _ => rest is [_, '\'', ..] && Prefixes.Contains(rest[0]) ? OpeningPrefix(rest[0]) : 0,
    };

    /// <summary>Finds the region of a text with a letter before its quote, such as N'text' or X'00'.</summary>
    /// <param name="prefix">Letter.</param>
    /// <returns>The state inside the region.</returns>
    private readonly int OpeningPrefix(char prefix) =>
        _syntax.HasBackslashes || (_syntax.HasEscapeStrings && prefix is 'e' or 'E') ? InEscapes : InText;

    /// <summary>Reads quoted text or a comment.</summary>
    /// <param name="rest">Text from its first character.</param>
    /// <param name="opening">State inside the region.</param>
    /// <returns>The kind of the token.</returns>
    private CodeTokenKind ReadRegion(ReadOnlySpan<char> rest, int opening)
    {
        State = opening;
        _position += (opening & KindMask) switch
        {
            InComment => CommentMark,
            InDollars => TagLength(rest),
            InEscapes or InText when rest[0] is not '\'' => 1 + 1,
            _ => 1,
        };
        Skip();
        return KindOf(opening);
    }

    /// <summary>Moves to the end of the present region.</summary>
    private void Skip()
    {
        var kind = State & KindMask;
        if (kind == InComment)
        {
            SkipComment();
            return;
        }

        if (kind == InDollars)
        {
            SkipDollars();
            return;
        }

        var quote = kind switch
        {
            InBackticks => '`',
            InBrackets => ']',
            InName or InDoubleText => '"',
            _ => '\'',
        };
        SkipQuotes(quote, kind is InEscapes or InDoubleText);
    }

    /// <summary>Moves to the end of a comment.</summary>
    private void SkipComment()
    {
        var depth = State >> KindBits;
        while (_position < _text.Length)
        {
            var rest = _text[_position..];
            var next = rest.IndexOfAny('*', '/');
            if (next < 0 || next + 1 >= rest.Length)
            {
                break;
            }

            var pair = rest.Slice(next, CommentMark);
            if (pair is "*/")
            {
                depth--;
                _position += next + CommentMark;
                if (depth == 0)
                {
                    State = 0;
                    return;
                }
            }
            else if (pair is "/*" && _syntax.HasNestedComments)
            {
                depth++;
                _position += next + CommentMark;
            }
            else
            {
                _position += next + 1;
            }
        }

        _position = _text.Length;
        State = InComment | (depth << KindBits);
    }

    /// <summary>Moves to the end of quoted text. A doubled quote is a part of it.</summary>
    /// <param name="quote">Closing quote.</param>
    /// <param name="hasBackslashes">Whether a backslash changes the next character.</param>
    private void SkipQuotes(char quote, bool hasBackslashes)
    {
        while (_position < _text.Length)
        {
            var rest = _text[_position..];
            var next = hasBackslashes ? rest.IndexOfAny(quote, '\\') : rest.IndexOf(quote);
            if (next < 0)
            {
                break;
            }

            var isDoubled = next + 1 < rest.Length && rest[next + 1] == quote;
            if (rest[next] is '\\' || isDoubled)
            {
                _position = Math.Min(_text.Length, _position + next + 1 + 1);
                continue;
            }

            _position += next + 1;
            State = 0;
            return;
        }

        _position = _text.Length;
    }

    /// <summary>Moves to the end of dollar quotes.</summary>
    private void SkipDollars()
    {
        while (_position < _text.Length)
        {
            var rest = _text[_position..];
            var next = rest.IndexOf('$');
            if (next < 0)
            {
                break;
            }

            var length = TagLength(rest[next..]);
            if (length > 0 && (InDollars | Hash(rest.Slice(next, length))) == State)
            {
                _position += next + length;
                State = 0;
                return;
            }

            _position += next + 1;
        }

        _position = _text.Length;
    }

    /// <summary>Reports whether the rest of a line is a comment.</summary>
    /// <param name="rest">Text from a place.</param>
    /// <returns>Whether a comment starts there.</returns>
    private readonly bool IsLineComment(ReadOnlySpan<char> rest) =>
        rest is ['#', ..]
            ? _syntax.HasHashComments
            : rest is ['-', '-', ..] && (_syntax.Language is not CodeLanguage.MySql || rest.Length == CommentMark || char.IsWhiteSpace(rest[CommentMark]));

    /// <summary>Reports whether an operator can follow the present token.</summary>
    /// <returns>Whether it ends a value. Comments change nothing.</returns>
    private readonly bool EndsValue() => Current.Kind switch
    {
        CodeTokenKind.Comment => _isOperand,
        CodeTokenKind.Symbol => Span is ")" or "]",
        _ => Current.Kind is not CodeTokenKind.Keyword,
    };

    /// <summary>Reports whether the next word names a table.</summary>
    /// <returns>Whether the present token introduces a table or is a part of its name.</returns>
    private readonly bool NamesTable() => Current.Kind switch
    {
        CodeTokenKind.Keyword => TableWords.Contains(Span),
        CodeTokenKind.Symbol => _isTable && _isQualified,
        CodeTokenKind.Function => false,
        _ => _isTable,
    };

    /// <summary>Reports whether a parameter starts at a place.</summary>
    /// <param name="rest">Text from that place.</param>
    /// <returns>Whether it is a mark followed by a name, or a question mark.</returns>
    private readonly bool IsParameter(ReadOnlySpan<char> rest)
    {
        if (!_syntax.IsMark(rest[0]))
        {
            return false;
        }

        // PostgreSQL also has operators such as ? and ?|, which follow a value.
        return rest[0] is '?'
            ? _syntax.Language is not CodeLanguage.PostgreSql || !_isOperand
            : StartsName(rest) && !IsSeparator(rest[0]);
    }

    /// <summary>Reports whether a mark is a part of the expression before it.</summary>
    /// <param name="mark">Mark.</param>
    /// <returns>Whether it is doubled, or a colon that separates the ends of a range or a name from its value.</returns>
    private readonly bool IsSeparator(char mark)
    {
        var previous = _position == 0 ? ' ' : _text[_position - 1];
        return previous == mark || (mark is ':' && (_isOperand || previous is '[' or '_' || char.IsLetterOrDigit(previous)));
    }

    /// <summary>Measures a word.</summary>
    /// <param name="rest">Text from its first character.</param>
    /// <returns>Its length.</returns>
    private readonly int WordLength(ReadOnlySpan<char> rest)
    {
        var length = 0;
        while (length < rest.Length && _syntax.IsWord(rest[length]))
        {
            length++;
        }

        return length;
    }

    /// <summary>Measures connected operators, which stop before a comment or parameter.</summary>
    /// <param name="rest">Text from the first character.</param>
    /// <returns>The length, one for brackets and separators.</returns>
    private readonly int OperatorLength(ReadOnlySpan<char> rest)
    {
        if (!Operators.Contains(rest[0]))
        {
            return 1;
        }

        var length = 1;
        while (length < rest.Length && Operators.Contains(rest[length]) && !StartsOther(length))
        {
            length++;
        }

        return length;
    }

    /// <summary>Reports whether something other than an operator starts inside of connected symbols.</summary>
    /// <param name="offset">Characters after the present position.</param>
    /// <returns>Whether a parameter or comment starts there.</returns>
    private readonly bool StartsOther(int offset)
    {
        var other = _text[(_position + offset)..];
        var previous = _text[_position + offset - 1];
        var isMark = _syntax.IsMark(other[0]) && other[0] != previous && ((other[0] is '?' && previous is not '@') || (other.Length > 1 && (char.IsLetterOrDigit(other[1]) || other[1] is '_')));
        return isMark || IsLineComment(other) || other is ['/', '*', ..];
    }

    /// <summary>Decides whether a word is a keyword, a type, a function or a name.</summary>
    private void Classify()
    {
        var kind = _isQualified ? CodeTokenKind.Word : _syntax.Words.Classify(Span);
        if (kind is CodeTokenKind.Word)
        {
            var next = _position;
            while (next < _text.Length && _text[next] is ' ')
            {
                next++;
            }

            kind = next < _text.Length && _text[next] is '(' && !_isTable ? CodeTokenKind.Function : kind;
        }

        Current = Current with { Kind = kind };
    }
}

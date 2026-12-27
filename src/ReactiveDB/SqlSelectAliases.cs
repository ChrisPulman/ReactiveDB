// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Inserts the optional AS keyword before select-list aliases, so that every later pass reads one alias form.</summary>
/// <remarks>
/// An alias is a name that follows a complete expression and ends its item. Reserved words, interval units and postfix
/// syntax keep their meaning. Other text is unchanged, so that invalid statements fail as written.
/// </remarks>
internal ref struct SqlSelectAliases
{
    /// <summary>Open groups inside select lists that need no heap buffer.</summary>
    private const int InitialFrames = 8;

    /// <summary>First keyword that starts a list with aliases.</summary>
    private const string Select = "SELECT";

    /// <summary>Second keyword that starts a list with aliases.</summary>
    private const string Returning = "RETURNING";

    /// <summary>Keyword before an explicit alias.</summary>
    private const string As = "AS";

    /// <summary>Text that needs a scan after a list. A malformed comment or escape string must fail in the scan.</summary>
    private static readonly string[] Continuations = [Select, Returning, "/*", "E'"];

    /// <summary>Characters of a column, a qualified column, a number or a wildcard.</summary>
    private static readonly SearchValues<char> Plain = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_.*");

    /// <summary>Words with a meaning in or after a select list.</summary>
    private static readonly FrozenDictionary<string, SqlSelectWord> Words = Create(
        (SqlSelectWord.Select, "SELECT"),
        (SqlSelectWord.As, "AS"),
        (SqlSelectWord.From, "FROM"),
        (SqlSelectWord.Clause, "WHERE HAVING WINDOW QUALIFY ORDER LIMIT OFFSET FETCH USING"),
        (SqlSelectWord.On, "ON"),
        (SqlSelectWord.Group, "GROUP"),
        (SqlSelectWord.Set, "UNION INTERSECT EXCEPT"),
        (SqlSelectWord.Returning, "RETURNING"),
        (SqlSelectWord.Not, "NOT"),
        (SqlSelectWord.Is, "IS"),
        (SqlSelectWord.Compare, "IN LIKE ILIKE GLOB BETWEEN"),
        (SqlSelectWord.Similar, "SIMILAR"),
        (SqlSelectWord.To, "TO"),
        (SqlSelectWord.Infix, "AND OR ESCAPE COLLATE OVER FILTER"),
        (SqlSelectWord.At, "AT"),
        (SqlSelectWord.With, "WITH"),
        (SqlSelectWord.Time, "TIME"),
        (SqlSelectWord.Zone, "ZONE"),
        (SqlSelectWord.Within, "WITHIN"),
        (SqlSelectWord.Distinct, "DISTINCT"),
        (SqlSelectWord.All, "ALL"),
        (SqlSelectWord.Case, "CASE"),
        (SqlSelectWord.Branch, "WHEN THEN ELSE"),
        (SqlSelectWord.CaseEnd, "END"),
        (SqlSelectWord.Interval, "INTERVAL"),
        (SqlSelectWord.Reserved, "NULL TRUE FALSE DEFAULT VALUES ASC DESC ANY SOME ISNULL NOTNULL PRECISION VARYING FOR TABLE"),
        (SqlSelectWord.Lead, "SET BY INTO JOIN INNER LEFT RIGHT FULL OUTER CROSS NATURAL LATERAL SEMI ANTI ASOF POSITIONAL TABLESAMPLE"),
        (SqlSelectWord.Mutation, "INSERT UPDATE DELETE MERGE"),
        (SqlSelectWord.Definition, "CREATE ALTER"));

    /// <summary>Phrases whose next word is not an operand, by the word and the token before it.</summary>
    private static readonly FrozenDictionary<(SqlSelectWord Word, SqlSelectWord Previous), SqlSelectWord> Phrases = new Dictionary<(SqlSelectWord Word, SqlSelectWord Previous), SqlSelectWord>
    {
        [(SqlSelectWord.Compare, SqlSelectWord.Not)] = SqlSelectWord.Compare,
        [(SqlSelectWord.Similar, SqlSelectWord.Not)] = SqlSelectWord.Similar,
        [(SqlSelectWord.To, SqlSelectWord.Similar)] = SqlSelectWord.Symbol,
        [(SqlSelectWord.Distinct, SqlSelectWord.Is)] = SqlSelectWord.DistinctFrom,
        [(SqlSelectWord.Distinct, SqlSelectWord.Not)] = SqlSelectWord.DistinctFrom,
        [(SqlSelectWord.From, SqlSelectWord.DistinctFrom)] = SqlSelectWord.Symbol,
        [(SqlSelectWord.On, SqlSelectWord.Distinct)] = SqlSelectWord.On,
        [(SqlSelectWord.Group, SqlSelectWord.Within)] = SqlSelectWord.Symbol,
        [(SqlSelectWord.Time, SqlSelectWord.At)] = SqlSelectWord.AtTime,
        [(SqlSelectWord.Zone, SqlSelectWord.AtTime)] = SqlSelectWord.Symbol,
        [(SqlSelectWord.Time, SqlSelectWord.With)] = SqlSelectWord.WithTime,
    }.ToFrozenDictionary();

    /// <summary>Reads a word without allocating its text.</summary>
    private static readonly FrozenDictionary<string, SqlSelectWord>.AlternateLookup<ReadOnlySpan<char>> Lookup = Words.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Original statement or batch.</summary>
    private readonly string _sql;

    /// <summary>Keyword insertions in source order, created for the first alias.</summary>
    private List<SqlEdit>? _edits;

    /// <summary>Select-list items that contain the current group. A group outside a select list has no frame.</summary>
    private Span<Frame> _frames;

    /// <summary>Number of saved items.</summary>
    private int _saved;

    /// <summary>Number of open groups.</summary>
    private int _depth;

    /// <summary>Position of the next continuation, or an earlier position when it is not known.</summary>
    private int _next;

    /// <summary>Number of continuations that the remaining text does not contain.</summary>
    private int _absent;

    /// <summary>Current item.</summary>
    private Item _item;

    /// <summary>Meaning of the preceding token.</summary>
    private SqlSelectWord _previous;

    /// <summary>End of the preceding token.</summary>
    private int _end;

    /// <summary>Whether the statement defines a schema object and its AS has not been read.</summary>
    private bool _definition;

    /// <summary>Whether the statement can have a RETURNING clause.</summary>
    private bool _mutation;

    /// <summary>Initializes a new instance of the <see cref="SqlSelectAliases"/> struct.</summary>
    /// <param name="sql">Original statement or batch.</param>
    /// <param name="frames">Initial buffer for open groups.</param>
    private SqlSelectAliases(string sql, Span<Frame> frames)
    {
        _sql = sql;
        _frames = frames;
    }

    /// <summary>Adds AS to each alias without it.</summary>
    /// <param name="sql">Original statement or batch.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>The same text, or a copy with explicit aliases.</returns>
    internal static string Normalize(string sql, CancellationToken token)
    {
        var select = sql.IndexOf(Select, StringComparison.OrdinalIgnoreCase);
        var returning = sql.IndexOf(Returning, StringComparison.OrdinalIgnoreCase);
        if (select < 0 && returning < 0)
        {
            return sql;
        }

        if (IsExplicit(sql, select, Select) && IsExplicit(sql, returning, Returning) && !SqlComments.CanFail(sql))
        {
            token.ThrowIfCancellationRequested();
            return sql;
        }

        var scanner = new SqlSelectAliases(sql, stackalloc Frame[InitialFrames]);
        var ordinal = 1;
        var tokens = SqlComments.Source(sql);
        while (tokens.MoveNext())
        {
            var (start, length, statement) = tokens.Current;
            token.ThrowIfCancellationRequested();
            if (statement != ordinal)
            {
                ordinal = statement;
                scanner.Finish();
            }

            scanner.Read(start, length);
            scanner._end = start + length;
            if (scanner.IsComplete())
            {
                break;
            }
        }

        scanner.Finish();
        return scanner._edits is { } edits ? SqlTokens.Apply(sql, edits) : sql;
    }

    /// <summary>Builds the word table.</summary>
    /// <param name="groups">Meanings with space-separated words.</param>
    /// <returns>Case-insensitive lookup.</returns>
    private static FrozenDictionary<string, SqlSelectWord> Create(params ReadOnlySpan<(SqlSelectWord Word, string Text)> groups)
    {
        var words = new Dictionary<string, SqlSelectWord>(StringComparer.OrdinalIgnoreCase);
        foreach (var (word, text) in groups)
        {
            foreach (var name in text.Split(' '))
            {
                words.Add(name, word);
            }
        }

        return words.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Checks without tokens whether no list after a keyword can have an alias without AS. Keywords inside literals are checked too.</summary>
    /// <param name="sql">Original statement or batch.</param>
    /// <param name="start">First keyword, or a negative number.</param>
    /// <param name="keyword">Keyword that starts a list.</param>
    /// <returns>Whether each list has only plain items. A keyword inside a checked list cannot start an item with an alias.</returns>
    private static bool IsExplicit(string sql, int start, string keyword)
    {
        var text = sql.AsSpan();
        while (start >= 0)
        {
            text = text[(start + keyword.Length)..];
            if (!SkipList(ref text))
            {
                return false;
            }

            start = text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }

    /// <summary>Skips plain items with optional explicit aliases up to FROM or the end of the statement.</summary>
    /// <param name="text">Text after the introducing keyword, advanced past the list.</param>
    /// <returns>Whether the complete list was skipped.</returns>
    private static bool SkipList(ref ReadOnlySpan<char> text)
    {
        while (true)
        {
            if (!SkipItem(ref text, out var next))
            {
                return false;
            }

            if (!next.IsEmpty)
            {
                return next.Equals("FROM", StringComparison.OrdinalIgnoreCase);
            }

            if (text.IsEmpty || text[0] == ';')
            {
                return true;
            }

            if (text[0] != ',')
            {
                return false;
            }

            text = text[1..];
        }
    }

    /// <summary>Skips one plain item with an optional explicit alias.</summary>
    /// <param name="text">Remaining text, advanced past the item and the next word.</param>
    /// <param name="next">Word after the item, or empty text before a delimiter.</param>
    /// <returns>Whether the item is complete.</returns>
    private static bool SkipItem(ref ReadOnlySpan<char> text, out ReadOnlySpan<char> next)
    {
        // A keyword can touch a number, as in 1AS.
        var item = ReadItem(ref text);
        next = default;
        if (item.IsEmpty || item.EndsWith(As, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        next = ReadItem(ref text);
        if (!next.Equals(As, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (ReadItem(ref text).IsEmpty)
        {
            return false;
        }

        next = ReadItem(ref text);
        return true;
    }

    /// <summary>Reads one plain item. A trailing dot would make the next word a name, and other letters or a dollar sign continue the word.</summary>
    /// <param name="text">Remaining text, advanced past the item.</param>
    /// <returns>The item, or empty text before another character.</returns>
    private static ReadOnlySpan<char> ReadItem(ref ReadOnlySpan<char> text)
    {
        text = text.TrimStart();
        var end = text.IndexOfAnyExcept(Plain);
        var item = end < 0 ? text : text[..end];
        if (item.EndsWith('.') || (end >= 0 && (text[end] == '$' || !char.IsAscii(text[end]))))
        {
            return [];
        }

        text = text[item.Length..];
        return item;
    }

    /// <summary>Recognizes strings and named parameters, including extended strings.</summary>
    /// <param name="text">Token.</param>
    /// <returns>Whether the token is a complete value.</returns>
    private static bool IsValue(ReadOnlySpan<char> text) => text[0] is '\'' or '$' || text[^1] == '\'';

    /// <summary>Recognizes numbers and positional parameters, which a name cannot touch.</summary>
    /// <param name="text">Token.</param>
    /// <returns>Whether the token is numeric.</returns>
    private static bool IsNumber(ReadOnlySpan<char> text) => text[0] == '?' || char.IsAsciiDigit(text[0]) || (text[0] == '.' && text.Length > 1);

    /// <summary>Recognizes clauses that end a select list after a complete expression.</summary>
    /// <param name="word">Word meaning.</param>
    /// <returns>Whether the list ends.</returns>
    private static bool EndsList(SqlSelectWord word) =>
        word is SqlSelectWord.From or SqlSelectWord.Clause or SqlSelectWord.On or SqlSelectWord.Group or SqlSelectWord.Set or SqlSelectWord.Returning;

    /// <summary>Recognizes operators between or after operands.</summary>
    /// <param name="word">Word meaning.</param>
    /// <returns>Whether an operand must follow.</returns>
    private static bool IsInfix(SqlSelectWord word) => word is SqlSelectWord.Not or SqlSelectWord.Is or SqlSelectWord.Compare or SqlSelectWord.Similar
        or SqlSelectWord.Infix or SqlSelectWord.At or SqlSelectWord.With or SqlSelectWord.Within;

    /// <summary>Recognizes words that can be an alias without AS.</summary>
    /// <param name="word">Word meaning.</param>
    /// <returns>Whether the word is not reserved after an expression.</returns>
    private static bool IsLabel(SqlSelectWord word) =>
        word is SqlSelectWord.Name or SqlSelectWord.To or SqlSelectWord.Time or SqlSelectWord.Zone or SqlSelectWord.Interval;

    /// <summary>Recognizes the end of an operand before RETURNING.</summary>
    /// <param name="word">Preceding token.</param>
    /// <returns>Whether a clause can follow.</returns>
    private static bool EndsOperand(SqlSelectWord word) =>
        word is SqlSelectWord.Name or SqlSelectWord.Value or SqlSelectWord.Number or SqlSelectWord.Close or SqlSelectWord.Reserved or SqlSelectWord.CaseEnd;

    /// <summary>Checks whether the remaining text cannot contain an alias.</summary>
    /// <returns>Whether the scan can stop.</returns>
    private bool IsComplete()
    {
        if (_item.State != SqlSelectState.Idle || _saved != 0)
        {
            return false;
        }

        while (_next < _end && _absent < Continuations.Length)
        {
            var found = _sql.AsSpan(_end).IndexOf(Continuations[_absent], StringComparison.OrdinalIgnoreCase);
            if (found >= 0)
            {
                _next = _end + found;
            }
            else
            {
                _absent++;
            }
        }

        return _absent == Continuations.Length;
    }

    /// <summary>Applies one source token.</summary>
    /// <param name="start">Token offset.</param>
    /// <param name="length">Token length.</param>
    private void Read(int start, int length)
    {
        var text = _sql.AsSpan(start, length);
        var first = text[0];
        if (IsValue(text))
        {
            Operand(_previous == SqlSelectWord.Interval && first == '\'' ? SqlSelectWord.IntervalText : SqlSelectWord.Value);
        }
        else if (IsNumber(text))
        {
            Operand(SqlSelectWord.Number);
        }
        else if (first == '"')
        {
            Quoted(start);
        }
        else if (first == '_' || char.IsLetterOrDigit(first))
        {
            Word(text, start);
        }
        else
        {
            Delimiter(first);
        }
    }

    /// <summary>Applies punctuation and operators.</summary>
    /// <param name="symbol">Token character.</param>
    private void Delimiter(char symbol)
    {
        switch (symbol)
        {
            case '(' or '[' or '{':
            {
                Open();
                break;
            }

            case ')' or ']' or '}':
            {
                Close();
                break;
            }

            case ',':
            {
                Commit();
                _item = new() { State = _item.State == SqlSelectState.Idle ? SqlSelectState.Idle : SqlSelectState.Operand };
                _previous = SqlSelectWord.Comma;
                break;
            }

            default:
            {
                Symbol(symbol);
                break;
            }
        }
    }

    /// <summary>Ends the statement.</summary>
    private void Finish()
    {
        Commit();
        _saved = 0;
        _depth = 0;
        _item = default;
        _previous = SqlSelectWord.Start;
        _definition = false;
        _mutation = false;
    }

    /// <summary>Accepts the alias at the end of an item.</summary>
    private void Commit()
    {
        if (_item is { State: SqlSelectState.Pending, Cases: 0 })
        {
            (_edits ??= []).Add(new(_item.Alias, 0, char.IsWhiteSpace(_sql[_item.Alias - 1]) ? "AS " : " AS "));
        }
    }

    /// <summary>Starts a select list.</summary>
    /// <param name="word">Introducing keyword.</param>
    private void Begin(SqlSelectWord word)
    {
        _item = new() { State = SqlSelectState.Operand };
        _previous = word;
    }

    /// <summary>Enters a group.</summary>
    private void Open()
    {
        ReadQuantity();
        Reject();
        if (_item.State != SqlSelectState.Idle)
        {
            Save();
        }

        _depth++;
        _item = default;
        _previous = SqlSelectWord.Open;
    }

    /// <summary>Keeps the item that contains the next group.</summary>
    private void Save()
    {
        if (_saved == _frames.Length)
        {
            var frames = new Frame[_saved << 1];
            _frames.CopyTo(frames);
            _frames = frames;
        }

        _frames[_saved] = new(_item, _depth);
        _saved++;
    }

    /// <summary>Returns to the item that contains the closed group. Outside a select list the item is empty.</summary>
    private void Restore()
    {
        _depth = Math.Max(0, _depth - 1);
        _item = default;
        if (_saved == 0 || _frames[_saved - 1].Depth != _depth)
        {
            return;
        }

        _saved--;
        _item = _frames[_saved].Item;
    }

    /// <summary>Leaves a group, which completes the containing operand.</summary>
    private void Close()
    {
        Commit();
        Restore();
        if (_item.Keys)
        {
            _item.Keys = false;
        }
        else if (_item.State == SqlSelectState.Operand)
        {
            _item.State = SqlSelectState.Complete;
        }

        _previous = SqlSelectWord.Close;
    }

    /// <summary>Applies a literal, which can also follow a type name.</summary>
    /// <param name="word">Literal kind.</param>
    private void Operand(SqlSelectWord word)
    {
        if (_item.State == SqlSelectState.Operand)
        {
            _item.State = SqlSelectState.Complete;
        }

        Reject();
        _previous = word;
    }

    /// <summary>Closes an item when more text follows a possible alias.</summary>
    private void Reject()
    {
        if (_item.State == SqlSelectState.Pending)
        {
            _item.State = SqlSelectState.Closed;
        }
    }

    /// <summary>Applies an operator.</summary>
    /// <param name="symbol">Operator character.</param>
    private void Symbol(char symbol)
    {
        ReadQuantity();
        Reject();
        _item.Interval = _item.Interval && KeepsInterval(symbol);
        if (symbol == '*' && _item.State == SqlSelectState.Operand && _previous != SqlSelectWord.Symbol)
        {
            _item.Star = true;
            _item.State = SqlSelectState.Closed;
        }
        else if (symbol != '!' && _item.State == SqlSelectState.Complete)
        {
            _item.State = SqlSelectState.Operand;
        }

        _previous = symbol == '.' ? SqlSelectWord.Dot : SqlSelectWord.Symbol;
    }

    /// <summary>Checks whether an operator belongs to the quantity of an interval.</summary>
    /// <param name="symbol">Operator character.</param>
    /// <returns>Whether a unit can still follow.</returns>
    private readonly bool KeepsInterval(char symbol) => _previous switch
    {
        SqlSelectWord.IntervalText => false,
        SqlSelectWord.Interval => symbol is '-' or '+',
        _ => symbol is '.' or ':' or '!',
    };

    /// <summary>Applies a quoted identifier.</summary>
    /// <param name="start">Token offset.</param>
    private void Quoted(int start)
    {
        if (_item.State == SqlSelectState.Complete)
        {
            Suggest(start);
        }
        else
        {
            Operand(SqlSelectWord.Name);
        }
    }

    /// <summary>Records a possible alias. A name that touches a number or a positional parameter is malformed.</summary>
    /// <param name="start">Token offset.</param>
    private void Suggest(int start)
    {
        _item.State = _previous == SqlSelectWord.Number && start == _end ? SqlSelectState.Closed : SqlSelectState.Pending;
        _item.Alias = start;
        _previous = SqlSelectWord.Name;
    }

    /// <summary>Treats the name after INTERVAL as its quantity when an operator or group follows.</summary>
    private void ReadQuantity()
    {
        if (_item is { State: SqlSelectState.Pending, Interval: true })
        {
            _item.State = SqlSelectState.Complete;
        }
    }

    /// <summary>Applies an unquoted word.</summary>
    /// <param name="text">Word.</param>
    /// <param name="start">Token offset.</param>
    private void Word(ReadOnlySpan<char> text, int start)
    {
        var word = _previous != SqlSelectWord.Dot && Lookup.TryGetValue(text, out var known) ? known : SqlSelectWord.Name;
        if (word == SqlSelectWord.Select && StartsQuery())
        {
            Begin(word);
            return;
        }

        if (_item.State == SqlSelectState.Idle)
        {
            Outside(word);
        }
        else if (_previous == SqlSelectWord.As)
        {
            _previous = SqlSelectWord.Name;
        }
        else if (!ReadUnit(text))
        {
            Inside(word, start);
        }
    }

    /// <summary>Applies a word within a select-list item.</summary>
    /// <param name="word">Word meaning.</param>
    /// <param name="start">Token offset.</param>
    private void Inside(SqlSelectWord word, int start)
    {
        if (_item.State == SqlSelectState.Operand)
        {
            Prefix(word);
        }
        else if (EndsList(word))
        {
            End(word);
        }
        else if (_item.State == SqlSelectState.Complete)
        {
            Suffix(word, start);
        }
        else
        {
            Reject();
            _previous = word;
        }
    }

    /// <summary>Separates the SELECT keyword from a column with that name.</summary>
    /// <returns>Whether a query starts.</returns>
    private readonly bool StartsQuery() => !_definition && (EndsOperand(_previous)
        || _previous is SqlSelectWord.Start or SqlSelectWord.Open or SqlSelectWord.As or SqlSelectWord.Set or SqlSelectWord.All or SqlSelectWord.Distinct);

    /// <summary>Tracks the statement form outside a select list.</summary>
    /// <param name="word">Word meaning.</param>
    private void Outside(SqlSelectWord word)
    {
        if (_depth == 0)
        {
            if (word == SqlSelectWord.Returning && _mutation && EndsOperand(_previous))
            {
                Begin(word);
                return;
            }

            _definition = word == SqlSelectWord.Definition || (_definition && word != SqlSelectWord.As);
            _mutation |= word == SqlSelectWord.Mutation;
        }

        _previous = word;
    }

    /// <summary>Consumes the unit of an interval literal.</summary>
    /// <param name="text">Word.</param>
    /// <returns>Whether the word is a unit.</returns>
    private bool ReadUnit(ReadOnlySpan<char> text)
    {
        if (!_item.Interval || _previous == SqlSelectWord.Interval || _item.State == SqlSelectState.Operand)
        {
            return false;
        }

        var unit = SqlIntervalUnit.Supports(text.ToString());
        _item.Interval = !unit && _previous != SqlSelectWord.IntervalText;
        if (unit)
        {
            _item.State = SqlSelectState.Complete;
            _previous = SqlSelectWord.Name;
        }

        return unit;
    }

    /// <summary>Ends the select list at a clause, except for the EXCEPT modifier of a star.</summary>
    /// <param name="word">Clause.</param>
    private void End(SqlSelectWord word)
    {
        _previous = word;
        if (_item.Star && word == SqlSelectWord.Set)
        {
            return;
        }

        Commit();
        _item = default;
        if (word == SqlSelectWord.Returning && _mutation && _depth == 0)
        {
            Begin(word);
        }
    }

    /// <summary>Applies a word where an operand is expected.</summary>
    /// <param name="word">Word meaning.</param>
    private void Prefix(SqlSelectWord word)
    {
        if (Continue(word))
        {
            return;
        }

        if (word == SqlSelectWord.From)
        {
            End(word);
            return;
        }

        var closed = word == SqlSelectWord.As || (word == SqlSelectWord.All && _previous == SqlSelectWord.Select);
        _item.State = closed ? SqlSelectState.Closed : SqlSelectState.Complete;
        _item.Interval |= word == SqlSelectWord.Interval;
        _previous = word is SqlSelectWord.Interval or SqlSelectWord.As ? word : SqlSelectWord.Name;
    }

    /// <summary>Continues a prefix operator, a conditional expression or a phrase of several words.</summary>
    /// <param name="word">Word meaning.</param>
    /// <returns>Whether an operand is still expected.</returns>
    private bool Continue(SqlSelectWord word)
    {
        if (word == SqlSelectWord.Name)
        {
            return false;
        }

        if (Phrases.TryGetValue((word, _previous), out var phrase))
        {
            _item.Keys |= word == SqlSelectWord.On;
            _previous = phrase;
            return true;
        }

        if (word is SqlSelectWord.Not or SqlSelectWord.Distinct or SqlSelectWord.Case || (word == SqlSelectWord.Branch && _item.Cases > 0))
        {
            _item.Cases += word == SqlSelectWord.Case ? 1 : 0;
            _previous = word;
            return true;
        }

        return false;
    }

    /// <summary>Applies a word after a complete expression.</summary>
    /// <param name="word">Word meaning.</param>
    /// <param name="start">Token offset.</param>
    private void Suffix(SqlSelectWord word, int start)
    {
        if (IsLabel(word))
        {
            Suggest(start);
            return;
        }

        _previous = word;
        if (IsInfix(word))
        {
            _item.State = SqlSelectState.Operand;
            _item.Interval = false;
        }
        else if (_item.Cases == 0 || word is not (SqlSelectWord.Branch or SqlSelectWord.CaseEnd))
        {
            _item.State = SqlSelectState.Closed;
        }
        else if (word == SqlSelectWord.Branch)
        {
            _item.State = SqlSelectState.Operand;
        }
        else
        {
            _item.Cases--;
        }
    }

    /// <summary>A saved item.</summary>
    /// <param name="Item">Item that contains a group.</param>
    /// <param name="Depth">Number of groups around the item.</param>
    private readonly record struct Frame(Item Item, int Depth);

    /// <summary>One select-list item.</summary>
    private record struct Item
    {
        /// <summary>Gets or sets the progress within the item.</summary>
        internal SqlSelectState State { get; set; }

        /// <summary>Gets or sets the number of open conditional expressions.</summary>
        internal int Cases { get; set; }

        /// <summary>Gets or sets the offset of the possible alias.</summary>
        internal int Alias { get; set; }

        /// <summary>Gets or sets a value indicating whether an interval can still take a unit.</summary>
        internal bool Interval { get; set; }

        /// <summary>Gets or sets a value indicating whether the item is a wildcard.</summary>
        internal bool Star { get; set; }

        /// <summary>Gets or sets a value indicating whether the next group holds DISTINCT ON keys.</summary>
        internal bool Keys { get; set; }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads the constraints of a stored CREATE TABLE statement, for sources whose catalogs omit their names and conditions.</summary>
internal sealed class StoredTable
{
    /// <summary>Text of the definition.</summary>
    private readonly string _sql;

    /// <summary>Tokens of the definition.</summary>
    private readonly List<StoredToken> _tokens;

    /// <summary>Column being read, or null inside a table constraint.</summary>
    private string? _column;

    /// <summary>Name that applies to the next constraint, or null.</summary>
    private string? _name;

    /// <summary>Initializes a new instance of the <see cref="StoredTable"/> class.</summary>
    /// <param name="sql">CREATE TABLE statement.</param>
    private StoredTable(string sql)
    {
        _sql = sql;
        _tokens = StoredToken.Read(sql);
    }

    /// <summary>Gets the keys with the names given by the user.</summary>
    internal List<KeyModel> Keys { get; } = [];

    /// <summary>Gets the row conditions.</summary>
    internal List<CheckModel> Checks { get; } = [];

    /// <summary>Gets the referencing columns of foreign keys by order, with the names given by the user.</summary>
    internal List<(string? Name, IReadOnlyList<string> Columns)> References { get; } = [];

    /// <summary>Gets the expressions of computed columns.</summary>
    internal Dictionary<string, string> Computed { get; } = [];

    /// <summary>Gets a value indicating whether an integer key is an ordinary column instead of the row number.</summary>
    internal bool HasNoRowNumber { get; private set; }

    /// <summary>Reads a definition.</summary>
    /// <param name="sql">CREATE TABLE statement, or null.</param>
    /// <returns>Its constraints, empty when the text has another form.</returns>
    internal static StoredTable Parse(string? sql)
    {
        var text = new StoredTable(sql ?? string.Empty);
        var open = text._tokens.FindIndex(static token => token.IsSymbol(StoredToken.Open));
        if (open >= 0)
        {
            var close = StoredToken.Closing(text._tokens, open);
            text.ReadBody(open + 1, close);
            text.HasNoRowNumber |= text._tokens[close..].Exists(static token => token.Is("ROWID"));
        }

        return text;
    }

    /// <summary>Finds the name that the user gave to a key.</summary>
    /// <param name="isPrimary">Whether it is the primary key.</param>
    /// <param name="columns">Key columns.</param>
    /// <returns>The name, or null.</returns>
    internal string? KeyName(bool isPrimary, IReadOnlyList<string> columns)
    {
        foreach (var key in Keys)
        {
            if (key.IsPrimary == isPrimary && NameList.AreEqual(key.Columns, columns))
            {
                return key.Name;
            }
        }

        return null;
    }

    /// <summary>Finds the name that the user gave to a foreign key.</summary>
    /// <param name="columns">Referencing columns.</param>
    /// <returns>The name, or null.</returns>
    internal string? ReferenceName(IReadOnlyList<string> columns)
    {
        foreach (var (name, names) in References)
        {
            if (NameList.AreEqual(names, columns))
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>Reads every column and constraint between the outer parentheses.</summary>
    /// <param name="start">First token.</param>
    /// <param name="end">Token after the last one.</param>
    private void ReadBody(int start, int end)
    {
        var index = start;
        while (index < end)
        {
            _name = null;
            _column = IsConstraint(index) ? null : _tokens[index].Text;
            index = _column is null ? index : index + 1;
            while (index < end && !_tokens[index].IsSymbol(","))
            {
                index = ReadToken(index);
            }

            index++;
        }
    }

    /// <summary>Reads one word of a column or constraint.</summary>
    /// <param name="index">Current token.</param>
    /// <returns>The next token.</returns>
    private int ReadToken(int index)
    {
        var token = _tokens[index];
        if (token.IsSymbol(StoredToken.Open))
        {
            return StoredToken.Closing(_tokens, index) + 1;
        }

        return token.Kind is StoredTokenKind.Word ? ReadWord(token.Text.ToUpperInvariant(), index + 1) : index + 1;
    }

    /// <summary>Reads what follows a keyword.</summary>
    /// <param name="word">Keyword in capitals.</param>
    /// <param name="next">Token after the keyword.</param>
    /// <returns>The next token to read.</returns>
    private int ReadWord(string word, int next) => word switch
    {
        "CONSTRAINT" => ReadName(next),
        "PRIMARY" => ReadKey(true, next + 1),
        "UNIQUE" => ReadKey(false, next),
        "CHECK" => ReadCheck(next),
        "FOREIGN" => ReadReference(next + 1),
        "REFERENCES" => ReadTarget(next),
        "AS" => ReadComputed(next),
        "NOT" or "DEFAULT" or "COLLATE" => SkipValue(next),
        _ => next,
    };

    /// <summary>Reads the name of the next constraint.</summary>
    /// <param name="next">Name token.</param>
    /// <returns>The next token to read.</returns>
    private int ReadName(int next)
    {
        _name = next < _tokens.Count ? _tokens[next].Text : null;
        return next + 1;
    }

    /// <summary>Reads a key of one column or a list of columns.</summary>
    /// <param name="isPrimary">Whether it is the primary key.</param>
    /// <param name="next">Token after the keywords.</param>
    /// <returns>The next token to read.</returns>
    private int ReadKey(bool isPrimary, int next)
    {
        // SQLite keeps an old rule: INTEGER PRIMARY KEY DESC on a column is not the row number.
        HasNoRowNumber |= isPrimary && _column is not null && next < _tokens.Count && _tokens[next].Is("DESC");
        var end = _column is null ? ReadColumns(next, out var columns) : ReadOwn(next, out columns);
        Keys.Add(new(_name, isPrimary, columns));
        _name = null;
        return end;
    }

    /// <summary>Reads a condition.</summary>
    /// <param name="next">Opening parenthesis.</param>
    /// <returns>The next token to read.</returns>
    private int ReadCheck(int next)
    {
        if (!IsOpen(next))
        {
            return next;
        }

        var end = StoredToken.Closing(_tokens, next);
        Checks.Add(new(_name, Inside(next, end)));
        _name = null;
        return end + 1;
    }

    /// <summary>Reads the referencing columns of a table constraint.</summary>
    /// <param name="next">Opening parenthesis.</param>
    /// <returns>The next token to read.</returns>
    private int ReadReference(int next)
    {
        var end = ReadColumns(next, out var columns);
        References.Add((_name, columns));
        _name = null;
        return end;
    }

    /// <summary>Reads a reference that belongs to one column. Table constraints were already added by their column list.</summary>
    /// <param name="next">Referenced table.</param>
    /// <returns>The next token to read.</returns>
    private int ReadTarget(int next)
    {
        if (_column is { } column)
        {
            References.Add((_name, [column]));
            _name = null;
        }

        return next + 1;
    }

    /// <summary>Reads the expression of a computed column.</summary>
    /// <param name="next">Opening parenthesis.</param>
    /// <returns>The next token to read.</returns>
    private int ReadComputed(int next)
    {
        if (_column is null || !IsOpen(next))
        {
            return next;
        }

        var end = StoredToken.Closing(_tokens, next);
        Computed[_column] = Inside(next, end);
        return end + 1;
    }

    /// <summary>Skips the value of a clause, which could be spelled like a keyword.</summary>
    /// <param name="next">Value token.</param>
    /// <returns>The next token to read.</returns>
    private int SkipValue(int next)
    {
        _name = null;
        return IsOpen(next) ? StoredToken.Closing(_tokens, next) + 1 : next + 1;
    }

    /// <summary>Uses the current column as a key of one column.</summary>
    /// <param name="next">Next token.</param>
    /// <param name="columns">The column.</param>
    /// <returns>The same token.</returns>
    private int ReadOwn(int next, out List<string> columns)
    {
        columns = [_column!];
        return next;
    }

    /// <summary>Reads a list of columns, ignoring collations and directions.</summary>
    /// <param name="open">Opening parenthesis.</param>
    /// <param name="columns">Column names.</param>
    /// <returns>The token after the list.</returns>
    private int ReadColumns(int open, out List<string> columns)
    {
        columns = [];
        var end = StoredToken.Closing(_tokens, open);
        for (var index = open; index < end; index++)
        {
            if (_tokens[index].IsSymbol(StoredToken.Open) || _tokens[index].IsSymbol(","))
            {
                columns.Add(_tokens[index + 1].Text);
            }
        }

        return end + 1;
    }

    /// <summary>Copies the text between two parentheses.</summary>
    /// <param name="open">Opening parenthesis.</param>
    /// <param name="close">Closing parenthesis.</param>
    /// <returns>The trimmed text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string Inside(int open, int close) => _sql[_tokens[open].End.._tokens[close].Start].Trim();

    /// <summary>Reports whether a token opens a group.</summary>
    /// <param name="index">Token.</param>
    /// <returns>Whether it is an opening parenthesis.</returns>
    private bool IsOpen(int index) => index < _tokens.Count && _tokens[index].IsSymbol(StoredToken.Open);

    /// <summary>Recognizes the start of a table constraint. A column can have the same name as a keyword.</summary>
    /// <param name="index">First token of an entry.</param>
    /// <returns>Whether it is not a column.</returns>
    private bool IsConstraint(int index)
    {
        var token = _tokens[index];
        return token.Is("CONSTRAINT")
            || ((token.Is("PRIMARY") || token.Is("FOREIGN")) && index + 1 < _tokens.Count && _tokens[index + 1].Is("KEY"))
            || ((token.Is("UNIQUE") || token.Is("CHECK")) && IsOpen(index + 1));
    }
}

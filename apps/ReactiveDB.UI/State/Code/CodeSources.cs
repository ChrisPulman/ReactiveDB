// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Code;

/// <summary>Finds the tables that a statement uses, also with aliases, in subqueries and as common table expressions.</summary>
/// <param name="excerpt">Statement.</param>
/// <param name="catalog">Names of the source.</param>
/// <param name="schema">Schema that is searched first, or null.</param>
internal sealed class CodeSources(CodeExcerpt excerpt, CodeCatalog catalog, string? schema)
{
    /// <summary>Words before the name of a table.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Introductions = NativeWords.Lookup("FROM", "JOIN", "UPDATE", "INTO", "TABLE", "USING", "TRUNCATE", "DESCRIBE");

    /// <summary>Words after which a table can have a short name.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Readers = NativeWords.Lookup("FROM", "JOIN", "LATERAL", "UPDATE", "INTO", "USING", "ONLY", ",");

    /// <summary>Found sources.</summary>
    private readonly List<CodeSource> _sources = [];

    /// <summary>Open parentheses: their token, the number of sources that were known before them and whether tables were listed around them.</summary>
    private readonly Stack<(int Token, int Sources, bool IsList)> _open = new();

    /// <summary>Tokens of the statement.</summary>
    private readonly List<CodeToken> _tokens = excerpt.Tokens;

    /// <summary>Whether a comma separates tables in the present parentheses.</summary>
    private bool _isList;

    /// <summary>Reads a statement.</summary>
    /// <param name="excerpt">Statement.</param>
    /// <param name="catalog">Names of the source.</param>
    /// <param name="schema">Schema that is searched first, or null.</param>
    /// <returns>The sources.</returns>
    internal static List<CodeSource> Read(CodeExcerpt excerpt, CodeCatalog catalog, string? schema)
    {
        var reader = new CodeSources(excerpt, catalog, schema);
        reader.Read();
        return reader._sources;
    }

    /// <summary>Reads the names of the columns that a query returns.</summary>
    /// <param name="tokens">Tokens of the statement.</param>
    /// <param name="text">Statement.</param>
    /// <param name="first">Token SELECT.</param>
    /// <param name="end">Token after the query.</param>
    /// <returns>Names of the columns that have one.</returns>
    private static List<ColumnModel> Results(List<CodeToken> tokens, string text, int first, int end)
    {
        var columns = new List<ColumnModel>();
        var depth = 0;
        for (var index = first + 1; index < end; index++)
        {
            var token = tokens[index];
            depth += Step(token, text);
            if (depth != 0)
            {
                continue;
            }

            var isEnd = index + 1 >= end || tokens[index + 1].Is(text, "FROM") || tokens[index + 1].Is(text, ",");
            if (isEnd && CodeNames.IsName(token))
            {
                columns.Add(new(CodeNames.Unquote(token.In(text)), string.Empty));
            }

            if (token.Is(text, "FROM"))
            {
                break;
            }
        }

        return columns;
    }

    /// <summary>Counts parentheses.</summary>
    /// <param name="token">Token.</param>
    /// <param name="text">Statement.</param>
    /// <returns>1 for an opening, -1 for a closing one and 0 for others.</returns>
    private static int Step(CodeToken token, string text)
    {
        if (token.Is(text, "("))
        {
            return 1;
        }

        return token.Is(text, ")") ? -1 : 0;
    }

    /// <summary>Reads the statement.</summary>
    private void Read()
    {
        var index = 0;
        while (index < _tokens.Count)
        {
            index++;
            index = _tokens[index - 1].Kind is CodeTokenKind.Symbol ? ReadSymbol(index) : ReadWord(index);
        }
    }

    /// <summary>Reports whether a token exists and is one of some words or symbols.</summary>
    /// <param name="index">Token.</param>
    /// <param name="words">Words.</param>
    /// <returns>Whether one of them matches.</returns>
    private bool Is(int index, params ReadOnlySpan<string> words)
    {
        if (index < 0 || index >= _tokens.Count)
        {
            return false;
        }

        foreach (var word in words)
        {
            if (_tokens[index].Is(excerpt.Text, word))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Follows parentheses and the list after FROM.</summary>
    /// <param name="index">Token after the symbol.</param>
    /// <returns>Next token to read.</returns>
    private int ReadSymbol(int index)
    {
        if (Is(index - 1, "("))
        {
            _open.Push((index - 1, _sources.Count, _isList));
            _isList = false;
            return index;
        }

        if (Is(index - 1, ")"))
        {
            return Close(index);
        }

        return _isList && Is(index - 1, ",") ? ReadTable(index) : index;
    }

    /// <summary>Follows words that start or end a list of tables.</summary>
    /// <param name="index">Token after the word.</param>
    /// <returns>Next token to read.</returns>
    private int ReadWord(int index)
    {
        var token = _tokens[index - 1];
        if (token.Kind is not (CodeTokenKind.Keyword or CodeTokenKind.Function))
        {
            return index;
        }

        _isList = Is(index - 1, "FROM") || (_isList && !Is(index - 1, "WHERE", "GROUP", "ORDER", "SELECT", "SET", "UNION", "HAVING", "LIMIT"));
        return Introductions.Contains(token.In(excerpt.Text)) ? ReadTable(index) : index;
    }

    /// <summary>Reads the table after a word such as FROM.</summary>
    /// <param name="index">First token of the name.</param>
    /// <returns>Token after the table.</returns>
    private int ReadTable(int index)
    {
        while (Is(index, "ONLY", "LATERAL", "IF", "NOT", "EXISTS"))
        {
            index++;
        }

        var next = index;
        var name = CodeNames.Read(_tokens, excerpt.Text, ref next);
        if (name.Count == 0 || (Is(next, "(") && _tokens[next - 1].Kind is CodeTokenKind.Function && !Is(index - 1, "INTO")))
        {
            return index;
        }

        var found = Resolve(name) with { Start = Start(), Place = _tokens[index].Start, NameEnd = Readers.Contains(_tokens[index - 1].In(excerpt.Text)) ? _tokens[next - 1].End : -1 };
        var last = _tokens[next - 1];
        var written = Alias(ref next) ?? (CodeNames.IsName(last) ? last.In(excerpt.Text).ToString() : name[^1]);
        _sources.Add(found with { Name = CodeNames.Unquote(written), Written = written, NamedAt = _tokens[next - 1].Start });
        return next;
    }

    /// <summary>Finds a table or common table expression.</summary>
    /// <param name="name">Parts of its name.</param>
    /// <returns>A source with its columns, which are missing when the name is not known.</returns>
    private CodeSource Resolve(List<string> name)
    {
        if (name.Count == 1 && _sources.FindLast(source => source.IsDefinition && source.Name.Equals(name[0], StringComparison.OrdinalIgnoreCase)) is { } known)
        {
            return new(known.Name, null, known.Columns, 0);
        }

        var table = catalog.Find(name, schema);
        return new(name[^1], table, table?.Columns ?? [], 0);
    }

    /// <summary>Returns the start of the present parentheses.</summary>
    /// <returns>First place at which a source of the present part is visible.</returns>
    private int Start() => _open.Count == 0 ? 0 : _tokens[_open.Peek().Token].Start;

    /// <summary>Reads an alias.</summary>
    /// <param name="index">Token after the source. Receives the token after the alias.</param>
    /// <returns>The alias as it is written, or null.</returns>
    private string? Alias(ref int index)
    {
        var next = Is(index, "AS") ? index + 1 : index;
        if (next >= _tokens.Count || _tokens[next].Kind is not (CodeTokenKind.Word or CodeTokenKind.Name))
        {
            return null;
        }

        index = next + 1;
        return _tokens[next].In(excerpt.Text).ToString();
    }

    /// <summary>Closes parentheses. Their sources are not visible outside, and what is in them can be a source itself.</summary>
    /// <param name="index">Token after the parenthesis.</param>
    /// <returns>Next token to read.</returns>
    private int Close(int index)
    {
        if (!_open.TryPop(out var opened))
        {
            return index;
        }

        var end = _tokens[index - 1].End;
        for (var source = opened.Sources; source < _sources.Count; source++)
        {
            _sources[source] = _sources[source] with { End = Math.Min(_sources[source].End, end) };
        }

        _isList = opened.IsList;
        return Is(opened.Token + 1, "SELECT", "WITH") ? AddQuery(opened.Token, index) : AddFunction(opened.Token, index);
    }

    /// <summary>Adds a query in parentheses. A common table expression has its name before the query, and a subquery behind it.</summary>
    /// <param name="opening">Opening parenthesis.</param>
    /// <param name="index">Token after the closing one.</param>
    /// <returns>Next token to read.</returns>
    private int AddQuery(int opening, int index)
    {
        var last = index - 1;
        var before = opening - 1;
        var isDefinition = before > 0 && Is(before, "AS") && CodeNames.IsName(_tokens[before - 1]);
        if ((isDefinition ? _tokens[before - 1].In(excerpt.Text).ToString() : Alias(ref index)) is not { } name)
        {
            return index;
        }

        _sources.Add(new(CodeNames.Unquote(name), null, Results(_tokens, excerpt.Text, opening + 1, last), Start())
        {
            IsDefinition = isDefinition,
            Place = _tokens[opening].Start,
            NamedAt = _tokens[(isDefinition ? before : index) - 1].Start,
            NameEnd = IsReader(before) ? _tokens[last].End : -1,
            Written = name,
        });
        return index;
    }

    /// <summary>Adds a function that returns rows, such as one that reads a file. Its short name follows it.</summary>
    /// <param name="opening">Opening parenthesis.</param>
    /// <param name="index">Token after the closing one.</param>
    /// <returns>Next token to read.</returns>
    private int AddFunction(int opening, int index)
    {
        var function = opening - 1;
        if (!IsReader(function - 1) || !CodeNames.IsName(_tokens[function]))
        {
            return index;
        }

        var end = _tokens[index - 1].End;
        var file = DataFile(opening + 1);
        var written = Alias(ref index);
        if ((written ?? file?.Item.Name) is { } name)
        {
            _sources.Add(new(CodeNames.Unquote(name), file, file?.Columns ?? [], Start())
            {
                Place = _tokens[opening].Start,
                NamedAt = _tokens[index - 1].Start,
                NameEnd = end,
                Written = written ?? string.Empty,
            });
        }

        return index;
    }

    /// <summary>Reports whether a source follows a token.</summary>
    /// <param name="index">Token.</param>
    /// <returns>Whether it introduces a source.</returns>
    private bool IsReader(int index) => Is(index, "FROM", "JOIN", "LATERAL", "USING") || (_isList && Is(index, ","));

    /// <summary>Finds the data file of the source that a function reads.</summary>
    /// <param name="index">First argument of the function.</param>
    /// <returns>The file with its columns, or null.</returns>
    private TableModel? DataFile(int index)
    {
        if (index >= _tokens.Count || _tokens[index].Kind is not CodeTokenKind.Text)
        {
            return null;
        }

        var path = _tokens[index].In(excerpt.Text).Trim('\'').ToString().Replace("''", "'", StringComparison.Ordinal);
        return path.Length == 0 ? null : catalog.Find([path], schema);
    }
}

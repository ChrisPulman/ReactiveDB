// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Native;

/// <summary>
/// Rewrites the table names of a statement so that it can run directly on one database. A connection resolves names through its own
/// selection, which the database does not know.
/// </summary>
internal sealed class NativeNameBinder
{
    /// <summary>Schema of temporary tables, which every database has.</summary>
    private const string TemporarySchema = "temp";

    /// <summary>Words followed by a table that exists already.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> TableWords =
        NativeWords.Lookup("FROM", "JOIN", "INTO", "UPDATE", "TABLE", "VIEW", "REFERENCES", "TRUNCATE", "ANALYZE", "USING", "COPY");

    /// <summary>Words followed by a table or by a function that produces one.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> SourceWords = NativeWords.Lookup("FROM", "JOIN", "USING");

    /// <summary>Words followed by an object that has no schema.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ObjectWords = NativeWords.Lookup("SEQUENCE", "INDEX", "MACRO", "FUNCTION");

    /// <summary>Words that can stand between a table word and its name.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Fillers = NativeWords.Lookup("TABLE", "IF", "NOT", "EXISTS", "ONLY", "LATERAL", "OR", "REPLACE");

    /// <summary>Words that end a search for a name.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Ends = NativeWords.Lookup("SELECT", "VALUES", "WITH", "SET", "FROM");

    /// <summary>Words that can follow a table without an alias.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Clauses = NativeWords.Lookup(
        "WHERE",
        "JOIN",
        "INNER",
        "LEFT",
        "RIGHT",
        "FULL",
        "OUTER",
        "CROSS",
        "NATURAL",
        "SEMI",
        "ANTI",
        "ASOF",
        "POSITIONAL",
        "ON",
        "USING",
        "GROUP",
        "HAVING",
        "WINDOW",
        "QUALIFY",
        "ORDER",
        "LIMIT",
        "OFFSET",
        "FETCH",
        "FOR",
        "SAMPLE",
        "TABLESAMPLE",
        "UNION",
        "EXCEPT",
        "INTERSECT",
        "SET",
        "WHEN",
        "RETURNING",
        "SELECT",
        "PIVOT",
        "UNPIVOT");

    /// <summary>Statement text.</summary>
    private readonly string _sql;

    /// <summary>Names available without qualification.</summary>
    private readonly NativeScope _scope;

    /// <summary>Names of attached databases.</summary>
    private readonly IReadOnlySet<string> _aliases;

    /// <summary>Position and length of every word.</summary>
    private readonly List<Range> _words = [];

    /// <summary>Names of queries declared by the statement.</summary>
    private readonly HashSet<string> _queries = NativeWords.Set();

    /// <summary>Databases named so far, with empty text for the primary one.</summary>
    private readonly HashSet<string> _catalogs = NativeWords.Set();

    /// <summary>Rewritten statement.</summary>
    private readonly StringBuilder _output = new();

    /// <summary>End of the text already copied.</summary>
    private int _copied;

    /// <summary>What the statement creates.</summary>
    private NativeCreation _creates;

    /// <summary>Initializes a new instance of the <see cref="NativeNameBinder"/> class.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="scope">Names available without qualification.</param>
    /// <param name="aliases">Names of attached databases.</param>
    private NativeNameBinder(string sql, NativeScope scope, IReadOnlySet<string> aliases)
    {
        _sql = sql;
        _scope = scope;
        _aliases = aliases;
    }

    /// <summary>Resolves the database of a statement and removes its name from the text.</summary>
    /// <param name="sql">One statement.</param>
    /// <param name="scope">Names available without qualification.</param>
    /// <param name="aliases">Names of attached databases.</param>
    /// <returns>The database and rewritten text, or null when the statement names more than one database.</returns>
    internal static NativeTarget? Bind(string sql, NativeScope scope, IReadOnlySet<string> aliases)
    {
        if (scope.IsMain && !MentionsCatalog(sql, aliases))
        {
            return new(scope.Catalog, sql);
        }

        var names = new NativeNameBinder(sql, scope, aliases);
        return names.Bind();
    }

    /// <summary>Reports whether a statement names an attached database.</summary>
    /// <param name="sql">One statement.</param>
    /// <param name="aliases">Names of attached databases.</param>
    /// <returns>Whether one is named before a period.</returns>
    internal static bool MentionsCatalog(ReadOnlySpan<char> sql, IReadOnlySet<string> aliases)
    {
        var words = new SqlWords(sql);
        while (words.MoveNext())
        {
            var end = words.Start + words.Current.Length;
            if (end < sql.Length && sql[end] is '.' && (words.Start == 0 || sql[words.Start - 1] is not '.') && IsCatalog(words.Current.ToString(), aliases))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds an attached database that a statement reads. A table or an alias can have the same name, and then the name before a column means that one.</summary>
    /// <param name="sql">One statement.</param>
    /// <param name="aliases">Names of attached databases.</param>
    /// <returns>The name of the database, or null when the statement reads none.</returns>
    internal static string? AttachedName(string sql, IReadOnlySet<string> aliases) =>
        aliases.Count == 0 ? null : AttachedName(StoredToken.Read(sql), aliases, NativeStatement.WithoutComments(sql).Contains("query_table", StringComparison.OrdinalIgnoreCase));

    /// <summary>Finds an attached database that a statement or the name of a table refers to.</summary>
    /// <param name="tokens">Statement or name.</param>
    /// <param name="aliases">Names of attached databases.</param>
    /// <param name="readsTexts">Whether texts can be names of tables, as for the function query_table.</param>
    /// <returns>The name of the database, or null.</returns>
    private static string? AttachedName(List<StoredToken> tokens, IReadOnlySet<string> aliases, bool readsTexts)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            var name = tokens[index].Text;
            if (IsQualifier(tokens, index) && aliases.Contains(name) && (FollowsSource(tokens, index) || !IsRelation(tokens, name)))
            {
                return name;
            }

            if (readsTexts && WrittenName(tokens[index], aliases) is { } written)
            {
                return written;
            }
        }

        return null;
    }

    /// <summary>Finds an attached database in a text that names a table. A list of texts in brackets is read as one quoted name.</summary>
    /// <param name="token">Token of a statement.</param>
    /// <param name="aliases">Names of attached databases.</param>
    /// <returns>The name of the database, or null.</returns>
    private static string? WrittenName(in StoredToken token, IReadOnlySet<string> aliases) => token.Kind switch
    {
        StoredTokenKind.Literal => AttachedName(StoredToken.Read(token.Text.Trim('\'')), aliases, false),
        StoredTokenKind.Quoted => AttachedName(StoredToken.Read(token.Text), aliases, token.Text.Contains('\'')),
        _ => null,
    };

    /// <summary>Reports whether a name is the first part of a longer one.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="index">Token to inspect.</param>
    /// <returns>Whether only a period follows it.</returns>
    private static bool IsQualifier(List<StoredToken> tokens, int index) =>
        tokens[index].IsName && index + 1 < tokens.Count && tokens[index + 1].IsSymbol(".") && (index == 0 || !tokens[index - 1].IsSymbol("."));

    /// <summary>Reports whether a name stands where only a table can.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="index">Token to inspect.</param>
    /// <returns>Whether a word such as FROM precedes it.</returns>
    private static bool FollowsSource(List<StoredToken> tokens, int index) =>
        index > 0 && tokens[index - 1].Kind is StoredTokenKind.Word && SourceWords.Contains(tokens[index - 1].Text);

    /// <summary>Reports whether a statement uses a name without qualifying anything with it, as for a table or an alias.</summary>
    /// <param name="tokens">Statement.</param>
    /// <param name="name">Name.</param>
    /// <returns>Whether a column can be qualified with it.</returns>
    private static bool IsRelation(List<StoredToken> tokens, string name)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            if (tokens[index].IsName && tokens[index].Text.Equals(name, StringComparison.OrdinalIgnoreCase) && !(index + 1 < tokens.Count && tokens[index + 1].IsSymbol(".")))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Recognizes a database name.</summary>
    /// <param name="name">Possible name.</param>
    /// <param name="aliases">Names of attached databases.</param>
    /// <returns>Whether it names the primary or an attached database.</returns>
    private static bool IsCatalog(string name, IReadOnlySet<string> aliases) =>
        aliases.Contains(name) || name.Equals(NativeScope.PrimaryCatalog, StringComparison.OrdinalIgnoreCase);

    /// <summary>Rewrites every name.</summary>
    /// <returns>The database and rewritten text, or null when the statement names more than one database.</returns>
    private NativeTarget? Bind()
    {
        Read();
        _creates = Created();
        var index = 0;
        while (index < _words.Count)
        {
            index = RewriteAt(index);
        }

        if (_catalogs.Count > 1)
        {
            return null;
        }

        _ = _output.Append(_sql, _copied, _sql.Length - _copied);
        var catalog = _scope.Catalog;
        foreach (var name in _catalogs)
        {
            catalog = name.Length == 0 ? null : name;
        }

        return new(catalog, _output.ToString());
    }

    /// <summary>Finds out what the statement creates.</summary>
    /// <returns>The kind of object.</returns>
    private NativeCreation Created()
    {
        if (!Is(0, "CREATE"))
        {
            return NativeCreation.None;
        }

        if (Is(1, "TEMP") || Is(1, "TEMPORARY"))
        {
            return NativeCreation.Temporary;
        }

        return Is(1, "INDEX") || Is(1, "UNIQUE") ? NativeCreation.Index : NativeCreation.Stored;
    }

    /// <summary>Rewrites the names at one position.</summary>
    /// <param name="index">Word to inspect.</param>
    /// <returns>The next word to inspect.</returns>
    private int RewriteAt(int index)
    {
        var word = _sql.AsSpan(_words[index]);
        var precedesTable = TableWords.Contains(word) || (_creates is NativeCreation.Index && Is(index, "ON"));
        if (!precedesTable && !ObjectWords.Contains(word))
        {
            return CopyColumn(index);
        }

        if (SourceWords.Contains(word) && IsCall(index + 1))
        {
            return index + 1;
        }

        return precedesTable && IsCreated(index)
            ? Rewrite(index, _creates is NativeCreation.Stored, true)
            : Rewrite(index, precedesTable, false);
    }

    /// <summary>Reports whether a word stands before the table or view that the statement creates.</summary>
    /// <param name="index">Word index.</param>
    /// <returns>Whether the next name is new.</returns>
    private bool IsCreated(int index) => _creates is NativeCreation.Stored or NativeCreation.Temporary && (Is(index, "TABLE") || Is(index, "VIEW"));

    /// <summary>Records every word and the names of declared queries.</summary>
    private void Read()
    {
        var words = new SqlWords(_sql);
        while (words.MoveNext())
        {
            var end = words.Start + words.Current.Length;
            _words.Add(words.Start..end);
            var last = _words.Count - 1;
            if (last > 0 && Is(last, "AS") && _sql.AsSpan(end).TrimStart() is ['(', ..])
            {
                _ = _queries.Add(_sql[_words[last - 1]]);
            }
        }
    }

    /// <summary>Compares a word with a keyword.</summary>
    /// <param name="index">Word index.</param>
    /// <param name="keyword">Expected keyword.</param>
    /// <returns>Whether they match.</returns>
    private bool Is(int index, string keyword) => index < _words.Count && _sql.AsSpan(_words[index]).Equals(keyword, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reports whether a word is the name of a function call.</summary>
    /// <param name="index">Word index.</param>
    /// <returns>Whether a parenthesis follows it.</returns>
    private bool IsCall(int index) => index < _words.Count && _sql.AsSpan(_words[index].End.Value).TrimStart() is ['(', ..];

    /// <summary>Reports whether only space or a comment separates a word from the previous one.</summary>
    /// <param name="index">Word index.</param>
    /// <returns>Whether the word can be the name that the previous one asks for.</returns>
    private bool Follows(int index)
    {
        var between = _sql.AsSpan(_words[index - 1].End.Value, _words[index].Start.Value - _words[index - 1].End.Value).Trim();
        return between.IsEmpty || between.StartsWith("--", StringComparison.Ordinal) || between.StartsWith("/*", StringComparison.Ordinal);
    }

    /// <summary>Reports whether a period joins a word to the next one.</summary>
    /// <param name="index">Word index.</param>
    /// <returns>Whether both belong to one name.</returns>
    private bool Continues(int index)
    {
        var end = _words[index].End.Value;
        return index + 1 < _words.Count && _words[index + 1].Start.Value == end + 1 && _sql[end] is '.';
    }

    /// <summary>Finds the end of a name.</summary>
    /// <param name="index">First word.</param>
    /// <returns>The last word joined to it by periods.</returns>
    private int LastPart(int index)
    {
        while (Continues(index))
        {
            index++;
        }

        return index;
    }

    /// <summary>Removes the database name from a column reference with three or more parts.</summary>
    /// <param name="index">First word.</param>
    /// <returns>The next word to inspect.</returns>
    private int CopyColumn(int index)
    {
        var last = LastPart(index);
        if (last > index + 1 && IsCatalog(_sql[_words[index]], _aliases))
        {
            Replace(_words[index].Start.Value, string.Empty, _words[index + 1].Start.Value);
        }

        return last + 1;
    }

    /// <summary>Rewrites the name after a table or object word.</summary>
    /// <param name="keyword">Table or object word.</param>
    /// <param name="qualifies">Whether the name belongs to a schema.</param>
    /// <param name="isNew">Whether the statement creates the name.</param>
    /// <returns>The next word to inspect.</returns>
    private int Rewrite(int keyword, bool qualifies, bool isNew)
    {
        var index = keyword + 1;
        while (index < _words.Count && Fillers.Contains(_sql.AsSpan(_words[index])))
        {
            index++;
        }

        if (index >= _words.Count || !Follows(index) || Ends.Contains(_sql.AsSpan(_words[index])))
        {
            return index;
        }

        var last = LastPart(index);
        if (last != index)
        {
            StripCatalog(index);
        }
        else if (qualifies)
        {
            Qualify(keyword, index, isNew);
        }

        return last + 1;
    }

    /// <summary>Records the database of a qualified name and removes it from the text.</summary>
    /// <param name="index">First word of the name.</param>
    private void StripCatalog(int index)
    {
        var name = _sql[_words[index]];
        if (IsCatalog(name, _aliases))
        {
            _ = _catalogs.Add(name.Equals(NativeScope.PrimaryCatalog, StringComparison.OrdinalIgnoreCase) ? string.Empty : name);
            Replace(_words[index].Start.Value, string.Empty, _words[index + 1].Start.Value);
        }
        else if (!name.Equals(TemporarySchema, StringComparison.OrdinalIgnoreCase))
        {
            _ = _catalogs.Add(_scope.Catalog ?? string.Empty);
        }
    }

    /// <summary>Adds the selected schema to a bare name.</summary>
    /// <param name="keyword">Word that precedes a table.</param>
    /// <param name="index">Name.</param>
    /// <param name="isNew">Whether the statement creates the name.</param>
    private void Qualify(int keyword, int index, bool isNew)
    {
        var name = _sql[_words[index]];
        if (_queries.Contains(name))
        {
            return;
        }

        _ = _catalogs.Add(_scope.Catalog ?? string.Empty);
        if (_scope.IsMain || !(isNew || _scope.Tables.Contains(name)))
        {
            return;
        }

        // Columns can refer to a table with a schema only through an alias.
        var isRead = SourceWords.Contains(_sql.AsSpan(_words[keyword])) && !(keyword > 0 && Is(keyword - 1, "DELETE"));
        var alias = isRead && !HasAlias(index) ? $" AS {name}" : string.Empty;
        Replace(_words[index].Start.Value, $"{_scope.Schema}.{name}{alias}", _words[index].End.Value);
    }

    /// <summary>Reports whether an alias follows a table.</summary>
    /// <param name="index">Name of the table.</param>
    /// <returns>Whether the next word is not the start of another clause.</returns>
    private bool HasAlias(int index) => index + 1 < _words.Count && Follows(index + 1) && !Clauses.Contains(_sql.AsSpan(_words[index + 1]));

    /// <summary>Copies unchanged text and then a replacement.</summary>
    /// <param name="start">Offset of the replaced text.</param>
    /// <param name="text">Replacement.</param>
    /// <param name="end">Offset after the replaced text.</param>
    private void Replace(int start, string text, int end)
    {
        _ = _output.Append(_sql, _copied, start - _copied).Append(text);
        _copied = end;
    }
}

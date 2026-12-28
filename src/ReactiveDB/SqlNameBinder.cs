// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Expands SQL macros and binds schema-qualified and unqualified relation names to catalog keys.</summary>
/// <param name="sql">Expanded statement.</param>
/// <param name="scope">Catalog lookup and search path.</param>
/// <param name="route">Optional attached relations.</param>
/// <remarks>
/// The pass works on tokens, so string constants, quoted identifiers and comments are never edited.
/// Relation names are bound only where a relation is expected: after FROM or JOIN in a query, INTO, UPDATE, TABLE, VIEW,
/// TRUNCATE, USING, REFERENCES, IF [NOT] EXISTS, DESCRIBE, an index's ON and ALTER ... RENAME TO. Names not found in the
/// temporary namespace or on the search path stay as written, so common table expressions and <c>main</c> objects bind as before.
/// </remarks>
internal sealed partial class SqlNameBinder(string sql, SqlNameScope scope, SqlAttachmentRoute? route)
{
    /// <summary>Statement head of creation statements.</summary>
    private const string Create = "CREATE";

    /// <summary>Table object kind.</summary>
    private const string Table = "TABLE";

    /// <summary>Token distance from a name to the next qualified part.</summary>
    private const int NextPart = 2;

    /// <summary>View object kind.</summary>
    private const string View = "VIEW";

    /// <summary>Words that introduce or qualify a relation position.</summary>
    private static readonly FrozenSet<string> Keywords = FrozenSet.ToFrozenSet(
        [
            "FROM", "JOIN", "INTO", "UPDATE", Table, View, "TRUNCATE", "USING", "EXISTS", "REFERENCES", "ON", "TO", "RENAME",
            "DESCRIBE", "DESC", "ANALYZE", "LATERAL", "IF", "NOT", "SAMPLE", "SET", "DISTINCT",
        ],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Keywords always followed by a relation name.</summary>
    private static readonly FrozenSet<string> Direct = FrozenSet.ToFrozenSet(
        ["INTO", "UPDATE", Table, View, "TRUNCATE", "USING", "EXISTS", "REFERENCES"],
        StringComparer.Ordinal);

    /// <summary>Object kinds recognized after CREATE, DROP or ALTER.</summary>
    private static readonly FrozenSet<string> Kinds = FrozenSet.ToFrozenSet([Table, View, "INDEX", "SEQUENCE"], StringComparer.Ordinal);

    /// <summary>Schemas whose relations are resolved by the engine rather than the catalog.</summary>
    private static readonly FrozenSet<string> Builtin = FrozenSet.ToFrozenSet(["information_schema", "recurring", "pg_catalog"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Statement tokens followed by the end marker.</summary>
    private readonly List<SqlToken> _tokens = SqlTokens.Tokenize(sql);

    /// <summary>Pending replacements.</summary>
    private readonly List<SqlEdit> _edits = [];

    /// <summary>Names declared before AS and a parenthesized query, such as common table expressions.</summary>
    private readonly List<string> _ctes = [];

    /// <summary>First word of the statement.</summary>
    private string _head = string.Empty;

    /// <summary>Object kind of a CREATE, DROP or ALTER statement.</summary>
    private string _kind = string.Empty;

    /// <summary>Whether the statement creates a temporary object.</summary>
    private bool _temporary;

    /// <summary>Key of the first bound relation, the target of DDL.</summary>
    private string? _first;

    /// <summary>Rewrites one statement for the given catalog and session.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="scope">Catalog lookup and search path.</param>
    /// <param name="route">Optional connection-local resolver.</param>
    /// <returns>Statement using catalog keys.</returns>
    /// <exception cref="KeyNotFoundException">An explicitly named catalog or schema does not exist.</exception>
    /// <exception cref="FormatException">Invalid macro call or temporary placement.</exception>
    /// <exception cref="InvalidOperationException">A persistent view depends on a temporary relation.</exception>
    internal static string Bind(string sql, in SqlNameScope scope, SqlAttachmentRoute? route = null)
    {
        if (!scope.Active && scope.Definitions.Security.IsEmpty && !sql.Contains('.') && !sql.Contains("TEMP", StringComparison.OrdinalIgnoreCase)
            && (route?.Catalog is null || !UsesCatalogContext(sql)))
        {
            if (!sql.Contains('"'))
            {
                return sql;
            }

            sql = SqlQuotedNames.Lower(SqlComments.Normalize(sql));
            return SqlQuotedNames.HasEncoded(sql) ? new SqlNameBinder(sql, scope, route).Run() : sql;
        }

        sql = SqlMacroExpander.Expand(SqlComments.Normalize(sql).TrimEnd(), scope.Definitions.Macros, scope.Definitions.TemporaryMacros, scope.Path);
        sql = SqlQuotedNames.Lower(SqlQueryTable.Rewrite(sql));
        return new SqlNameBinder(sql, scope, route).Run();
    }

    /// <summary>Skips tokenization for ordinary point queries in a selected main schema.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Whether a catalog or path expression may need rebinding.</returns>
    private static bool UsesCatalogContext(string sql) =>
        sql.Contains("current_", StringComparison.OrdinalIgnoreCase) || sql.Contains("in_search_path", StringComparison.OrdinalIgnoreCase);

    /// <summary>Removes the catalog qualifier and decodes stored keys.</summary>
    /// <param name="parts">Name parts.</param>
    /// <returns>Schema and name, a single name, or an over-qualified name.</returns>
    /// <exception cref="KeyNotFoundException">An unknown catalog.</exception>
    private static List<string> Normalize(List<string> parts)
    {
        const int qualified = 3;
        if (parts.Count == qualified)
        {
            if (!parts[0].Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase))
            {
                throw new KeyNotFoundException($"Unknown catalog '{parts[0]}'.");
            }

            parts.RemoveAt(0);
        }

        if (parts is [var single] && single.Contains(SqlSchemaNames.Separator, StringComparison.Ordinal))
        {
            var (schema, name) = SqlSchemaNames.Split(single);
            return [schema, name];
        }

        return parts;
    }

    /// <summary>Rewrites the statement.</summary>
    /// <returns>Bound text.</returns>
    private string Run()
    {
        Classify();
        if (_kind == "SEQUENCE" || IsShowList())
        {
            return SqlTokens.Apply(sql, _edits);
        }

        DeclareCtes();
        var levels = new List<bool> { true };
        var previous = string.Empty;
        var before = string.Empty;
        for (var index = 0; index < _tokens.Count; index++)
        {
            var token = _tokens[index];
            var keyword = index == 0 && _head == "SHOW" ? "DESCRIBE" : Keyword(token);
            index = Step(index, keyword, levels, previous, before);
            before = previous;
            previous = keyword;
        }

        return SqlTokens.Apply(sql, _edits);
    }

    /// <summary>Gets the upper-case keyword of a token, or an empty string.</summary>
    /// <param name="token">Token.</param>
    /// <returns>Keyword or empty.</returns>
    private string Keyword(SqlToken token) =>
        token.Kind == SqlTokenKind.Word && Keywords.Contains(SqlTokens.Text(sql, token)) ? SqlTokens.Upper(sql, token) : string.Empty;

    /// <summary>Tracks parenthesis levels and binds names.</summary>
    /// <param name="index">Token index.</param>
    /// <param name="keyword">Keyword of the token.</param>
    /// <param name="levels">Whether each open level is a query.</param>
    /// <param name="previous">Preceding keyword.</param>
    /// <param name="before">Keyword before that.</param>
    /// <returns>Last token consumed.</returns>
    private int Step(int index, string keyword, List<bool> levels, string previous, string before)
    {
        switch (_tokens[index].Kind)
        {
            case SqlTokenKind.Open:
            {
                levels.Add(SqlTokens.Upper(sql, _tokens[index + 1]) is "SELECT" or "WITH" or "FROM" or "VALUES");
                return index;
            }

            case SqlTokenKind.Close when levels.Count > 1:
            {
                levels.RemoveAt(levels.Count - 1);
                return index;
            }

            case SqlTokenKind.Word or SqlTokenKind.Quoted when keyword.Length == 0:
            {
                return Name(index, previous, before, levels[^1]);
            }

            default:
            {
                return index;
            }
        }
    }

    /// <summary>Finds the statement head, object kind and TEMP marker.</summary>
    private void Classify()
    {
        const int search = 6;
        _head = SqlTokens.Upper(sql, _tokens[0]);
        if (_head is not (Create or "DROP" or "ALTER"))
        {
            return;
        }

        var marker = -1;
        for (var index = 1; index < Math.Min(search, _tokens.Count); index++)
        {
            var word = SqlTokens.Upper(sql, _tokens[index]);
            if (Kinds.Contains(word))
            {
                _kind = word;
                break;
            }

            marker = word is "TEMP" or "TEMPORARY" ? index : marker;
        }

        MarkTemporary(marker);
    }

    /// <summary>Removes a TEMP marker from a temporary table or view creation.</summary>
    /// <param name="marker">Marker index, or minus one.</param>
    private void MarkTemporary(int marker)
    {
        if (marker < 0 || _head != Create || _kind is not (Table or View))
        {
            return;
        }

        _temporary = true;
        _edits.Add(new(_tokens[marker].Start, _tokens[marker].Length, string.Empty));
    }

    /// <summary>Records names followed by an optional column list, AS and an opening parenthesis.</summary>
    private void DeclareCtes()
    {
        for (var index = 0; index < _tokens.Count - 1; index++)
        {
            if (_tokens[index].Kind == SqlTokenKind.Word && DeclaresQuery(index))
            {
                _ctes.Add(SqlTokens.Text(sql, _tokens[index]));
            }
        }
    }

    /// <summary>Tests whether a word is followed by an optional column list, AS and a parenthesis.</summary>
    /// <param name="index">Word index.</param>
    /// <returns>Whether the word names a parenthesized query.</returns>
    private bool DeclaresQuery(int index)
    {
        var next = index + 1;
        if (_tokens[next].Kind == SqlTokenKind.Open)
        {
            next = SqlTokens.Matching(_tokens, next) + 1;
            if (next == 0)
            {
                return false;
            }
        }

        return SqlTokens.Upper(sql, _tokens[next]) == "AS" && _tokens[next + 1].Kind == SqlTokenKind.Open;
    }

    /// <summary>Binds a name if it occupies a relation position.</summary>
    /// <param name="index">First name token.</param>
    /// <param name="previous">Preceding keyword.</param>
    /// <param name="before">Keyword before that.</param>
    /// <param name="query">Whether the current parenthesis level is a query.</param>
    /// <returns>Last token consumed.</returns>
    private int Name(int index, string previous, string before, bool query)
    {
        var end = index;
        var parts = new List<string> { SqlIdentifier.Decode(SqlTokens.Text(sql, _tokens[index])) };
        while (_tokens[end + 1].Kind == SqlTokenKind.Dot && _tokens[end + NextPart].Kind is SqlTokenKind.Word or SqlTokenKind.Quoted)
        {
            end += NextPart;
            parts.Add(SqlIdentifier.Decode(SqlTokens.Text(sql, _tokens[end])));
        }

        var call = _tokens[end + 1].Kind == SqlTokenKind.Open;
        if (!IsRelation(index, previous, before, query && !call))
        {
            return CurrentSchema(index, end, parts, call);
        }

        var key = Resolve(parts, previous == "TO", previous is "FROM" or "JOIN");
        key = QuoteDescriptionKey(index, end, key);
        var edit = Span(index, end, key ?? string.Empty);
        if (key is not null && !sql.AsSpan(edit.Start, edit.Length).SequenceEqual(key))
        {
            _edits.Add(edit);
        }

        return end;
    }

    /// <summary>Decides whether a name occupies a relation position.</summary>
    /// <param name="index">Name index.</param>
    /// <param name="previous">Preceding keyword.</param>
    /// <param name="before">Keyword before that.</param>
    /// <param name="source">Whether a FROM or JOIN name here would be a stored relation.</param>
    /// <returns>Whether the name is a relation.</returns>
    private bool IsRelation(int index, string previous, string before, bool source) => (_kind, previous) switch
    {
        ("INDEX", _) => previous == "ON",
        (_, "FROM" or "JOIN") => source && before != "DISTINCT",
        (_, "TO") => before == "RENAME" && _head == "ALTER",
        (_, "DESCRIBE" or "DESC") => IsDescriptionRelation(index),
        (_, "ANALYZE") => index == 1,
        _ => Direct.Contains(previous),
    };

    /// <summary>Replaces <c>current_schema</c> with the first search path entry when the path has changed.</summary>
    /// <param name="index">Name index.</param>
    /// <param name="end">Last name token.</param>
    /// <param name="parts">Name parts.</param>
    /// <param name="call">Whether a parenthesis follows.</param>
    /// <returns>Last token consumed.</returns>
    private int CurrentSchema(int index, int end, List<string> parts, bool call)
    {
        if (parts is not [var name] || !IsContextName(index))
        {
            return end;
        }

        var catalog = route?.Catalog ?? SqlInformation.Catalog;
        if (call && SqlCatalogFunctions.UsesPath(name))
        {
            const char separator = SqlSchemaNames.Separator;
            _edits.Add(Span(index, end, $"{name}{separator}{catalog}{separator}{string.Join(separator, scope.Path)}"));
            return end;
        }

        return ReplaceContext(index, end, name, call, catalog);
    }

    /// <summary>Substitutes the selected schema or catalog for context expressions.</summary>
    /// <param name="index">First token.</param>
    /// <param name="end">Last name token.</param>
    /// <param name="name">Bare identifier.</param>
    /// <param name="call">Whether parentheses follow.</param>
    /// <param name="catalog">Active catalog.</param>
    /// <returns>Last consumed token.</returns>
    private int ReplaceContext(int index, int end, string name, bool call, string catalog)
    {
        var schema = name.Equals("CURRENT_SCHEMA", StringComparison.OrdinalIgnoreCase);
        var database = name.Equals("CURRENT_CATALOG", StringComparison.OrdinalIgnoreCase)
            || (call && name.Equals("CURRENT_DATABASE", StringComparison.OrdinalIgnoreCase));
        if (!schema && !database)
        {
            return end;
        }

        var last = call && _tokens[end + NextPart].Kind == SqlTokenKind.Close ? end + NextPart : end;
        _edits.Add(Span(index, last, $"'{(schema ? SqlQuotedNames.Decode(scope.Path[0]) : catalog).Replace("'", "''", StringComparison.Ordinal)}'"));
        return last;
    }

    /// <summary>Checks whether a bare keyword may use the active catalog or path.</summary>
    /// <param name="index">Token position.</param>
    /// <returns>Whether the token can be rebound.</returns>
    private bool IsContextName(int index) =>
        (scope.PathChanged || route?.Catalog is not null) && _tokens[index].Kind == SqlTokenKind.Word
        && (index == 0 || SqlTokens.Upper(sql, _tokens[index - 1]) != "AS");

    /// <summary>Creates an edit covering a token range.</summary>
    /// <param name="first">First token.</param>
    /// <param name="last">Last token.</param>
    /// <param name="text">Replacement.</param>
    /// <returns>Edit.</returns>
    private SqlEdit Span(int first, int last, string text) =>
        new(_tokens[first].Start, _tokens[last].Start + _tokens[last].Length - _tokens[first].Start, text);

    /// <summary>Resolves a relation reference to its catalog key.</summary>
    /// <param name="parts">Name parts.</param>
    /// <param name="rename">Whether the name is a RENAME TO destination.</param>
    /// <param name="source">Whether the name is a FROM or JOIN source, which a common table expression can shadow.</param>
    /// <returns>Catalog key, or null to keep the name as written.</returns>
    private string? Resolve(List<string> parts, bool rename, bool source) =>
        route?.Resolve(parts, sql) ?? ResolveLocal(parts, rename, source);

    /// <summary>Resolves a primary relation.</summary>
    /// <param name="parts">Decoded name.</param>
    /// <param name="rename">Rename destination.</param>
    /// <param name="source">Query source.</param>
    /// <returns>Local relation key.</returns>
    private string? ResolveLocal(List<string> parts, bool rename, bool source)
    {
        parts = Normalize(parts);
        if (parts.Count > NextPart || (parts.Count == NextPart && Builtin.Contains(parts[0])))
        {
            return string.Join('.', parts);
        }

        var creation = rename || IsCreation();
        if (source && parts is [var single] && _ctes.Exists(name => name.Equals(single, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var key = Locate(parts, creation, rename);
        Check(key, creation);
        _first ??= key;
        return key;
    }

    /// <summary>Tests whether the next bound name is the target of CREATE TABLE or CREATE VIEW.</summary>
    /// <returns>Whether the name is created.</returns>
    private bool IsCreation() => _first is null && _head == Create && _kind is Table or View;

    /// <summary>Chooses the schema of an unqualified created name.</summary>
    /// <param name="rename">Whether the name is a RENAME TO destination.</param>
    /// <returns>Owning schema.</returns>
    /// <exception cref="KeyNotFoundException">The creation schema no longer exists.</exception>
    /// <exception cref="FormatException">The renamed object is neither a table nor a view.</exception>
    private string Owner(bool rename)
    {
        if (_temporary)
        {
            return SqlSchemaNames.Temporary;
        }

        return rename ? SqlSchemaNames.Split(_first ?? throw new FormatException("RENAME TO supports tables and views only.")).Schema : scope.Schema(scope.Path[0]);
    }

    /// <summary>Finds or places the catalog key of a name.</summary>
    /// <param name="parts">Schema and name, or a name.</param>
    /// <param name="creation">Whether the name is created.</param>
    /// <param name="rename">Whether the name is a RENAME TO destination.</param>
    /// <returns>Catalog key.</returns>
    /// <exception cref="KeyNotFoundException">An unknown schema.</exception>
    private string Locate(List<string> parts, bool creation, bool rename)
    {
        if (parts is [var schema, var name])
        {
            // A catalog name stands for its default schema, unless a schema has the same name.
            var catalog = schema.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase) && !scope.Definitions.Schemas.Contains(schema);
            return scope.Key(catalog ? SqlInformation.Schema : scope.Schema(schema), name);
        }

        return creation ? scope.Key(Owner(rename), parts[0]) : scope.Find(parts[0]) ?? parts[0];
    }

    /// <summary>Enforces temporary placement and dependency rules.</summary>
    /// <param name="key">Bound key.</param>
    /// <param name="creation">Whether the key is created.</param>
    /// <exception cref="FormatException">A TEMP object outside the temp schema.</exception>
    /// <exception cref="InvalidOperationException">A persistent view depends on a temporary relation.</exception>
    private void Check(string key, bool creation)
    {
        var temporary = SqlSchemaNames.IsTemporary(key);
        if (creation)
        {
            _temporary = !_temporary || temporary ? temporary : throw new FormatException("Temporary objects can only be created in the temp schema.");
            return;
        }

        if (temporary && !_temporary && _head == Create && _kind == View)
        {
            throw new InvalidOperationException("A persistent view cannot depend on a temporary relation.");
        }
    }
}

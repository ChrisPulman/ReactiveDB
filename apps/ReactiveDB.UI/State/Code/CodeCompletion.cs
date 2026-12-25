// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Code;

/// <summary>Proposes names and words for a place in a statement.</summary>
/// <param name="syntax">Language.</param>
/// <param name="dialect">Writes names.</param>
/// <param name="catalog">Names of the source.</param>
/// <param name="schema">Schema that is searched first, or null.</param>
internal sealed class CodeCompletion(CodeSyntax syntax, ISqlDialect dialect, CodeCatalog catalog, string? schema)
{
    /// <summary>Order of proposals that fit less than the others.</summary>
    private const int Later = 4;

    /// <summary>Order of what is in other schemas, and of functions, where a table is expected.</summary>
    private const int Others = 1;

    /// <summary>Order of the words that can start a statement.</summary>
    private const int First = -1;

    /// <summary>Description of a schema.</summary>
    private const string SchemaText = "Schema";

    /// <summary>Text of <see cref="Followers"/>.</summary>
    private const string FollowerWords =
        """
        ANTI AS ASOF CROSS DEFAULT EXCEPT FETCH FOR FORCE FROM FULL GROUP HAVING IGNORE INDEXED INNER INTERSECT JOIN LATERAL LEFT LIMIT NATURAL OFFSET ON OPTION ORDER OUTPUT PARTITION
        PIVOT POSITIONAL QUALIFY RETURNING RIGHT SELECT SEMI SET STRAIGHT_JOIN TABLESAMPLE UNION UNPIVOT USE USING VALUES WHERE WINDOW WITH
        """;

    /// <summary>Words before the name of a table.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> TableWords =
        NativeWords.Lookup("FROM", "JOIN", "INTO", "UPDATE", "TABLE", "VIEW", "TRUNCATE", "DESCRIBE", "DESC", "REFERENCES", "SUMMARIZE", "EXISTS", "ANALYZE", "ONLY");

    /// <summary>Words that start a statement.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Starts =
        NativeWords.Lookup("SELECT", "INSERT", "UPDATE", "DELETE", "CREATE", "ALTER", "DROP", "WITH", "EXPLAIN", "MERGE", "TRUNCATE", "BEGIN", "COMMIT", "ROLLBACK", "SET", "SHOW", "DESCRIBE");

    /// <summary>Words that can follow a table.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Followers = NativeWords.Lookup(FollowerWords.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Writes names.</summary>
    private readonly CodeNaming _naming = new(syntax, dialect);

    /// <summary>Writes conditions from foreign keys.</summary>
    private readonly CodeJoins _joins = new(new(syntax, dialect));

    /// <summary>Found proposals.</summary>
    private readonly List<CompletionItem> _items = [];

    /// <summary>Finds proposals.</summary>
    /// <param name="excerpt">Statement.</param>
    /// <param name="isAsked">Whether the user asked, so that proposals can appear without typed letters.</param>
    /// <returns>The proposals.</returns>
    internal CompletionList Find(CodeExcerpt excerpt, bool isAsked)
    {
        _items.Clear();
        var place = CompletionPlace.Find(excerpt);
        var isExpected = isAsked || place.Prefix.Length > 0 || place.Qualifier.Count > 0;
        if (!excerpt.IsCode || place.IsName || !isExpected)
        {
            return CompletionList.Empty;
        }

        var sources = CodeSources.Read(excerpt, catalog, schema);
        var isOptional = place.Previous >= 0 && sources.Exists(source => source.NameEnd == place.Previous);
        if (isOptional)
        {
            AddWords(place.Prefix, false, excerpt, static word => Followers.Contains(word));
        }
        else
        {
            Fill(place, excerpt, sources);
        }

        return CompletionList.Create(place.Start, place.Prefix, _items) with { IsOptional = isOptional };
    }

    /// <summary>Reports whether a source has a column.</summary>
    /// <param name="source">Source.</param>
    /// <param name="column">Name of the column.</param>
    /// <returns>Whether it exists.</returns>
    private static bool Has(CodeSource source, string column)
    {
        foreach (var other in source.Columns)
        {
            if (other.Name.Equals(column, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a table is in a schema or database.</summary>
    /// <param name="item">Table.</param>
    /// <param name="qualifier">Names before a dot.</param>
    /// <returns>Whether the names are those of the table.</returns>
    private static bool IsIn(CatalogItem item, IReadOnlyList<string> qualifier) =>
        qualifier[^1].Equals(item.Schema ?? item.Database, StringComparison.OrdinalIgnoreCase)
        && (qualifier.Count == 1 || qualifier[^(1 + 1)].Equals(item.Database ?? NativeScope.PrimaryCatalog, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reports whether the user writes keywords in small letters.</summary>
    /// <param name="prefix">Typed letters.</param>
    /// <param name="excerpt">Statement, whose first keyword counts when nothing is typed yet.</param>
    /// <returns>Whether proposals have small letters as well.</returns>
    private static bool IsLower(string prefix, CodeExcerpt excerpt)
    {
        var sample = prefix.Length > 0 ? prefix : excerpt.Tokens.Find(static token => token.Kind is CodeTokenKind.Keyword).In(excerpt.Text);
        return !sample.IsEmpty && char.IsLower(sample[0]);
    }

    /// <summary>Collects proposals.</summary>
    /// <param name="place">Place.</param>
    /// <param name="excerpt">Statement.</param>
    /// <param name="sources">Every source of the statement.</param>
    private void Fill(CompletionPlace place, CodeExcerpt excerpt, List<CodeSource> sources)
    {
        // A name does not propose itself while it is written.
        var visible = sources.FindAll(source => source.IsVisible(excerpt.Offset) && source.Place != place.NameStart && source.NamedAt != place.Start);
        if (place.Qualifier.Count > 0)
        {
            AddQualified(place.Qualifier, visible);
        }
        else if (place.Target is { } target)
        {
            AddColumns(sources.FindAll(source => source.Place == target), false);
        }
        else if (place.Before is { } before && TableWords.Contains(before))
        {
            AddTables(sources, place.IsRead ? visible : [], place.IsRead);
        }
        else
        {
            AddExpression(place, visible, excerpt);
        }
    }

    /// <summary>Adds what a name before a dot contains.</summary>
    /// <param name="qualifier">Names before the dot.</param>
    /// <param name="visible">Sources of the statement.</param>
    private void AddQualified(IReadOnlyList<string> qualifier, List<CodeSource> visible)
    {
        var named = visible.FindAll(source => qualifier.Count == 1 && source.Name.Equals(qualifier[0], StringComparison.OrdinalIgnoreCase));
        if (named.Count > 0)
        {
            AddColumns(named, false);
            return;
        }

        foreach (var table in catalog.Tables)
        {
            if (IsIn(table.Item, qualifier))
            {
                AddTable(table, _naming.Table(table.Item.Name));
            }
        }

        foreach (var item in catalog.Schemas)
        {
            if (qualifier.Count == 1 && qualifier[0].Equals(item.Database, StringComparison.OrdinalIgnoreCase))
            {
                _items.Add(new(item.Name, _naming.Table(item.Name), CompletionKind.Schema, SchemaText));
            }
        }
    }

    /// <summary>Adds the columns of sources.</summary>
    /// <param name="sources">Sources.</param>
    /// <param name="isQualified">Whether columns that several sources have are written with their source.</param>
    private void AddColumns(List<CodeSource> sources, bool isQualified)
    {
        foreach (var source in sources)
        {
            foreach (var column in source.Columns)
            {
                var detail = column.Type;
                if (sources.Count > 1)
                {
                    detail = detail.Length == 0 ? source.Name : $"{detail} · {source.Name}";
                }

                var name = _naming.Column(column.Name);
                var isShared = isQualified && source.Written.Length > 0 && sources.Exists(other => !ReferenceEquals(other, source) && Has(other, column.Name));
                _items.Add(isShared
                    ? new($"{source.Name}.{column.Name}", $"{source.Written}.{name}", CompletionKind.Column, detail)
                    : new(column.Name, name, CompletionKind.Column, detail));
            }
        }
    }

    /// <summary>Adds tables, schemas and functions that return rows.</summary>
    /// <param name="sources">Every source of the statement.</param>
    /// <param name="joined">Sources to which a foreign key can lead.</param>
    /// <param name="isRead">Whether rows are read, so that queries and functions can be used too.</param>
    private void AddTables(List<CodeSource> sources, List<CodeSource> joined, bool isRead)
    {
        foreach (var source in joined)
        {
            AddRelated(source);
        }

        foreach (var table in catalog.Tables)
        {
            AddTable(table, IsLocal(table.Item) ? _naming.Local(table.Item) : _naming.Relation(table.Item));
        }

        foreach (var item in catalog.Schemas)
        {
            var name = item.Database is null ? _naming.Table(item.Name) : $"{_naming.Table(item.Database)}.{_naming.Table(item.Name)}";
            _items.Add(new(item.Name, name, CompletionKind.Schema, SchemaText) { Order = Others });
        }

        if (!isRead)
        {
            return;
        }

        foreach (var source in sources.FindAll(static source => source.IsDefinition))
        {
            _items.Add(new(source.Name, _naming.Table(source.Name), CompletionKind.Table, "Common table expression"));
        }

        AddFunctions(static function => function.IsTable, Others);
    }

    /// <summary>Reports whether a table is found without its schema.</summary>
    /// <param name="item">Table.</param>
    /// <returns>Whether its schema is the selected or the usual one.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsLocal(CatalogItem item) => CodeCatalog.IsLocal(item, schema);

    /// <summary>Adds a table.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Name as SQL.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void AddTable(TableModel table, string name)
    {
        var kind = table.Item.Kind is CatalogKind.View ? "View" : "Table";
        _items.Add(IsLocal(table.Item)
            ? new(table.Item.Name, name, CompletionKind.Table, kind)
            : new(table.Item.Name, name, CompletionKind.Table, $"{kind} in {table.Item.Schema ?? table.Item.Database}") { Order = Others });
    }

    /// <summary>Adds the tables to which foreign keys of a source lead or from which they come, with their condition.</summary>
    /// <param name="source">Source.</param>
    private void AddRelated(CodeSource source)
    {
        if (source.Table is not { } table)
        {
            return;
        }

        foreach (var other in catalog.Tables)
        {
            var name = other.Item.Name;
            foreach (var condition in _joins.Conditions(source.Written, table, _naming.Column(name), other))
            {
                var written = IsLocal(other.Item) ? _naming.Local(other.Item) : _naming.Relation(other.Item);
                _items.Add(new($"{name} ON {condition}", $"{written} ON {condition}", CompletionKind.Join, "Foreign key") { Order = First });
            }
        }
    }

    /// <summary>Adds what an expression or the next clause can contain.</summary>
    /// <param name="place">Place.</param>
    /// <param name="visible">Sources of the statement.</param>
    /// <param name="excerpt">Statement.</param>
    private void AddExpression(CompletionPlace place, List<CodeSource> visible, CodeExcerpt excerpt)
    {
        var isStart = place.Before is null;
        if (!isStart)
        {
            if (place.Before is "ON" && visible is [.., var joined])
            {
                AddJoins(visible, joined);
            }

            AddColumns(visible, true);
            foreach (var source in visible.FindAll(static source => source.Written.Length > 0))
            {
                _items.Add(new(source.Name, source.Written, CompletionKind.Source, source.Table is null ? "Query of this statement" : $"Alias of {source.Table.Item.Name}"));
            }

            AddFunctions(static function => !function.IsTable, 0);
        }

        if (visible.Count == 0 && place is { Before: "SELECT", Prefix.Length: > 0 })
        {
            AddAllColumns();
        }

        AddWords(place.Prefix, isStart, excerpt, static _ => true);
    }

    /// <summary>Adds conditions from foreign keys between the last joined source and the ones before it.</summary>
    /// <param name="visible">Sources of the statement.</param>
    /// <param name="joined">Last source.</param>
    private void AddJoins(List<CodeSource> visible, CodeSource joined)
    {
        foreach (var source in visible)
        {
            if (ReferenceEquals(source, joined) || source.Table is null || joined.Table is null)
            {
                continue;
            }

            foreach (var condition in _joins.Conditions(source.Written, source.Table, joined.Written, joined.Table))
            {
                _items.Add(new(condition, condition, CompletionKind.Join, "Foreign key") { Order = First });
            }
        }
    }

    /// <summary>Adds the columns of every table, because the tables are often written after the columns.</summary>
    private void AddAllColumns()
    {
        foreach (var table in catalog.Tables)
        {
            foreach (var column in table.Columns)
            {
                _items.Add(new(column.Name, _naming.Column(column.Name), CompletionKind.Column, $"{column.Type} · {table.Item.Name}") { Order = Later });
            }
        }
    }

    /// <summary>Adds functions.</summary>
    /// <param name="matches">Selects them.</param>
    /// <param name="order">Order.</param>
    private void AddFunctions(Func<CodeFunction, bool> matches, int order)
    {
        foreach (var function in catalog.Functions.Items)
        {
            if (function.IsWord || !matches(function))
            {
                continue;
            }

            var signature = function.Signatures[0];
            var kind = function.Category == CodeFunction.Own ? CompletionKind.Macro : CompletionKind.Function;
            _items.Add(new(function.Name, function.Start, kind, signature[Math.Min(signature.Length, function.Name.Length)..]) { Order = order });
        }
    }

    /// <summary>Adds keywords, types and functions without parentheses in the case that the user prefers.</summary>
    /// <param name="prefix">Typed letters.</param>
    /// <param name="isStart">Whether a statement starts here.</param>
    /// <param name="excerpt">Statement.</param>
    /// <param name="matches">Selects them.</param>
    private void AddWords(string prefix, bool isStart, CodeExcerpt excerpt, Func<string, bool> matches)
    {
        var isLower = IsLower(prefix, excerpt);
        AddKeywords(syntax.Words.Keywords, isLower, isStart, matches);
        AddKeywords(syntax.Words.Types, isLower, isStart, matches);
        foreach (var function in catalog.Functions.Items)
        {
            if (!function.IsWord || !matches(function.Name.ToUpperInvariant()))
            {
                continue;
            }

            var text = isLower ? function.Name : function.Name.ToUpperInvariant();
            _items.Add(new(text, text, CompletionKind.Function, function.Signatures[0][function.Name.Length..]));
        }
    }

    /// <summary>Adds words without a value.</summary>
    /// <param name="words">Keywords or types in capital letters.</param>
    /// <param name="isLower">Whether to insert small letters.</param>
    /// <param name="isStart">Whether a statement starts here.</param>
    /// <param name="matches">Selects them.</param>
    private void AddKeywords(IReadOnlyList<string> words, bool isLower, bool isStart, Func<string, bool> matches)
    {
        foreach (var word in words)
        {
            if (!matches(word) || catalog.Functions.Find(word) is { IsWord: true })
            {
                continue;
            }

            var text = isLower ? word.ToLowerInvariant() : word;
            _items.Add(new(text, text, CompletionKind.Keyword, string.Empty) { Order = isStart && Starts.Contains(word) ? First : 0 });
        }
    }
}

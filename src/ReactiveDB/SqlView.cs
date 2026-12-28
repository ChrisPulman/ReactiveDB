// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Stores a read-only query and its public output names without retaining any source rows.</summary>
/// <param name="definition">Query text.</param>
/// <param name="names">Names captured at creation.</param>
/// <param name="categories">Names that the query produced at creation, or null for a definition of an earlier release.</param>
internal sealed class SqlView(string definition, string[] names, string[]? categories = null) : ITableState
{
    /// <summary>Projection that can reuse the original stream and its column metadata.</summary>
    private static readonly Regex All = new(
        @"\A\s*SELECT\s+\*\s+FROM\s+(?<source>\w+)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Unfiltered wildcard source, resolved afresh in the caller's snapshot.</summary>
    private readonly string _source = All.Match(definition.TrimEnd()).Groups["source"].Value;

    /// <summary>Published declarations for a standalone projection with no catalog dependencies.</summary>
    private string?[]? _standaloneTypes;

    /// <summary>Gets the original query text without expanding dependencies.</summary>
    internal string Definition => definition;

    /// <summary>Gets a value indicating whether the query needs a reader that accepts quoted relation names.</summary>
    internal bool QualifiesQuotedNames => SqlQuotedNames.QualifiesEncoded(definition);

    /// <inheritdoc/>
    IEnumerable<string> ITableState.ColumnNames => names;

    /// <inheritdoc/>
    long? ITableState.RowCount => null;

    /// <inheritdoc/>
    bool ITableState.CanInsert => false;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    int ITableState.SerializationWork(bool journal) => 0;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    ITableState ITableState.Fork(bool trackChanges) => this;

    /// <inheritdoc/>
    ITableState ITableState.ForkStaged() => this;

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">Views cannot be mutated.</exception>
    ValueTask<long> ITableState.ExecuteAsync(Match command, SqlWriteContext context, List<Row>? output, CancellationToken token) =>
        throw new InvalidOperationException("A view is read-only.");

    /// <inheritdoc/>
    /// <exception cref="FormatException">Recursive expansion or incompatible projection.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    SqlResult ISqlSource.Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken) =>
        QueryCore(statement, catalog, null, cancellationToken);

    /// <summary>Resolves the projection before a definition becomes visible.</summary>
    /// <param name="query">Stored SQL.</param>
    /// <param name="labels">Optional public column list.</param>
    /// <param name="resolve">Staged sources.</param>
    /// <param name="token">Binding cancellation.</param>
    /// <param name="bindings">Captured extension services.</param>
    /// <returns>Validated definition.</returns>
    /// <exception cref="FormatException">Duplicate labels or incompatible widths.</exception>
    internal static async ValueTask<SqlView> CreateAsync(string query, string labels, Func<string, ISqlSource> resolve, CancellationToken token, SqlStatementBindings? bindings = null)
    {
        var result = CatalogQuery.Execute(query, new(resolve, 1, Bindings: bindings), token);
        if (result.Rows is SqlDeferred pending)
        {
            result = await pending.ResolveAsync(token).ConfigureAwait(false);
        }

        var columns = labels.Length == 0 ? result.Names : labels.Split(',', StringSplitOptions.TrimEntries);
        if (columns.Length != result.Names.Length || new HashSet<string>(columns, StringComparer.OrdinalIgnoreCase).Count != columns.Length)
        {
            throw new FormatException("View column names must be distinct and match the query width.");
        }

        return new(query, columns, result.Names);
    }

    /// <summary>Restores a definition without depending on catalog record order.</summary>
    /// <param name="entry">Query followed by its column names.</param>
    /// <returns>Immutable view.</returns>
    internal static SqlView Read(JsonElement entry)
    {
        var count = entry.GetArrayLength() - 1;
        string[]? categories = null;
        var last = entry[count];
        if (last.ValueKind == JsonValueKind.Array)
        {
            categories = new string[last.GetArrayLength()];
            for (var i = 0; i < categories.Length; i++)
            {
                categories[i] = RecoveryContent.Text(last[i]);
            }

            count--;
        }

        var columns = new string[count];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = RecoveryContent.Text(entry[index + 1]);
        }

        var text = RecoveryContent.Text(entry[0]);
        var definition = SqlQuotedNames.Lower(text);
        categories = Unquote(categories ?? columns, text, definition) ?? categories;
        return new(definition, Encode(columns, definition), categories is null ? null : Encode(categories, definition));
    }

    /// <summary>Reports direct and statically declared projection types.</summary>
    /// <param name="resolve">Underlying relation lookup.</param>
    /// <returns>Declared types in view order or null for a computed source.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string?[]? DeclaredTypes(Func<string, ISqlSource?> resolve) => DeclaredTypes(resolve, []);

    /// <summary>Writes a self-contained declaration in a checkpoint or journal entry.</summary>
    /// <param name="writer">Catalog writer.</param>
    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartArray();
        writer.WriteStringValue(SqlQuotedNames.Restore(definition));
        foreach (var name in names)
        {
            writer.WriteStringValue(SqlQuotedNames.Decode(name));
        }

        if (categories is not null)
        {
            writer.WriteStartArray();
            foreach (var category in categories)
            {
                writer.WriteStringValue(SqlQuotedNames.Decode(category));
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
    }

    /// <summary>Binds the stored input with its pinned owner while binding the caller's expressions as the caller.</summary>
    /// <param name="statement">Caller projection.</param>
    /// <param name="catalog">Caller catalog.</param>
    /// <param name="resolve">Owner resolver.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Projected rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal SqlResult QueryOwner(Match statement, in SqlCatalog catalog, Func<string, ISqlSource> resolve, CancellationToken token) =>
        QueryCore(statement, catalog, resolve, token);

    /// <summary>Requires the columns that the query produced at creation.</summary>
    /// <param name="current">Names that the query produces now.</param>
    /// <exception cref="FormatException">The width changed, or a source column changed its name or position.</exception>
    internal void RequireSource(string[] current)
    {
        if (current.Length != names.Length)
        {
            throw new FormatException("The view projection changed width. Replace the view to bind its new columns.");
        }

        if (categories is not null && !SameNames(current, categories))
        {
            throw new FormatException("The source columns of the view changed. Replace the view to bind its new columns.");
        }
    }

    /// <summary>Encodes stored labels that the query wrote as quoted names. A label that is query text stays as it is.</summary>
    /// <param name="labels">Stored column labels.</param>
    /// <param name="definition">Lowered query.</param>
    /// <returns>The same array.</returns>
    private static string[] Encode(string[] labels, string definition)
    {
        for (var index = 0; index < labels.Length; index++)
        {
            var encoded = SqlQuotedNames.Encode(labels[index]);
            labels[index] = SqlQuotedNames.IsEncoded(encoded) && definition.Contains(labels[index], StringComparison.Ordinal) && !definition.Contains(encoded, StringComparison.Ordinal)
                ? labels[index]
                : encoded;
        }

        return labels;
    }

    /// <summary>Gets the labels that a query from an earlier release now produces. That release kept the quotes of an ordinary name in a label.</summary>
    /// <param name="labels">Stored column labels.</param>
    /// <param name="text">Stored query.</param>
    /// <param name="definition">Lowered query.</param>
    /// <returns>The new labels, or null when no label changes.</returns>
    private static string[]? Unquote(string[] labels, string text, string definition)
    {
        if (!Array.Exists(labels, static label => label.Contains('"')))
        {
            return null;
        }

        string[]? result = null;
        foreach (var token in SqlTokens.Tokenize(text))
        {
            var quoted = SqlTokens.Text(text, token);
            if (token.Kind != SqlTokenKind.Quoted || definition.Contains(quoted, StringComparison.Ordinal))
            {
                continue;
            }

            var name = SqlIdentifier.Decode(quoted);
            if (SqlQuotedNames.IsEncoded(SqlQuotedNames.Encode(name)))
            {
                continue;
            }

            // A pivot writes its measure in lower case.
            result = Array.ConvertAll(result ?? labels, label => label
                .Replace(quoted, name, StringComparison.Ordinal)
                .Replace(quoted.ToLowerInvariant(), name.ToLowerInvariant(), StringComparison.Ordinal));
        }

        return result;
    }

    /// <summary>Compares written column names, which identify the columns behind a wildcard.</summary>
    /// <param name="current">Names that the query produces now.</param>
    /// <param name="stored">Names that it produced at creation.</param>
    /// <returns>Whether every position keeps its name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SameNames(string[] current, string[] stored) =>
        SqlQuotedNames.Decode(current).AsSpan().SequenceEqual(SqlQuotedNames.Decode(stored), StringComparer.OrdinalIgnoreCase);

    /// <summary>Resolves the catalog declarations for a joined source.</summary>
    /// <param name="name">Source name.</param>
    /// <param name="resolve">Owning relation lookup.</param>
    /// <param name="active">Current expansion path.</param>
    /// <returns>Names and declarations, or null for unsupported sources.</returns>
    private static (string[] Names, string?[] Types)? ResolveJoinTypes(string name, Func<string, ISqlSource?> resolve, HashSet<SqlView> active)
    {
        var dependency = resolve(name);
        if (dependency is SqlTable joinedTable)
        {
            return (Array.ConvertAll(joinedTable.Layout.Columns, static column => column.Name), Array.ConvertAll(joinedTable.Layout.Columns, static column => (string?)column.TypeName));
        }

        return dependency is SqlView joinedView && joinedView.DeclaredTypes(resolve, active) is { } declarations
            ? ((string[])[.. ((ITableState)joinedView).ColumnNames], declarations)
            : null;
    }

    /// <summary>Binds a stored view and its caller projection under the appropriate authorization.</summary>
    /// <param name="statement">Statement.</param>
    /// <param name="catalog">Catalog.</param>
    /// <param name="owner">Owner.</param>
    /// <param name="cancellationToken">CancellationToken.</param>
    /// <returns>The operation result.</returns>
    /// <exception cref="FormatException">The view is recursive or its projection changed.</exception>
    private SqlResult QueryCore(Match statement, SqlCatalog catalog, Func<string, ISqlSource>? owner, CancellationToken cancellationToken)
    {
        const int maximumDepth = 64;
        if (catalog.Depth >= maximumDepth)
        {
            throw new FormatException("Recursive view or too many nested views.");
        }

        if (owner is null && _source.Length != 0 && catalog.Resolve(_source) is SqlTable table && Matches(table.Layout.Columns))
        {
            return ((ITableState)table).Query(statement, catalog, cancellationToken);
        }

        var permissions = SqlPermissionContext.Current;
        SqlResult input;
        if (owner is null)
        {
            if (permissions is not null)
            {
                SqlSecuritySql.CheckQuery(definition, permissions);
            }

            var context = SqlSequenceBindings.Bind(definition, SqlSequence.Empty, null, catalog.Random);
            input = CatalogQuery.Execute(definition, catalog with { Depth = catalog.Depth + 1 }, cancellationToken, context);
        }
        else
        {
            using var invocation = SqlPermissionContext.Suspend();
            input = CatalogQuery.Execute(definition, new(owner, catalog.Depth + 1, Random: catalog.Random), cancellationToken);
        }

        if (input.Rows is SqlDeferred pending)
        {
            return pending.Then(resolved =>
            {
                if (!SqlQuotedNames.Decode(resolved.Names).AsSpan().SequenceEqual(SqlQuotedNames.Decode(categories ?? names)))
                {
                    throw new FormatException("The dynamic view changed columns. Replace the view to bind its new columns.");
                }

                var renamed = resolved with
                {
                    Names = names,
                    Rows = names.AsSpan().SequenceEqual(resolved.Names) ? resolved.Rows : SqlSet.Remap(resolved.Rows, names, resolved.Names, cancellationToken)
                };
                return BindInput(renamed, statement, catalog, cancellationToken);
            });
        }

        RequireSource(input.Names);
        return BindInput(input, statement, catalog, cancellationToken);
    }

    /// <summary>Caches only catalog-independent declarations and keeps the returned array private to the caller.</summary>
    /// <returns>Standalone field types or null for unsupported definitions.</returns>
    private string?[]? DescribeStandalone()
    {
        var standalone = SqlViewTypes.Standalone(definition, names.Length);
        if (standalone is not null)
        {
            Volatile.Write(ref _standaloneTypes, (string?[])standalone.Clone());
        }

        return standalone;
    }

    /// <summary>Walks owning catalog dependencies without binding or enumerating data.</summary>
    /// <param name="resolve">Owning relation lookup.</param>
    /// <param name="active">Current expansion path.</param>
    /// <returns>Declared types, or null for unsupported or recursive definitions.</returns>
    private string?[]? DeclaredTypes(Func<string, ISqlSource?> resolve, HashSet<SqlView> active)
    {
        const int maximumDepth = 64;
        if (active.Count >= maximumDepth || !active.Add(this))
        {
            return null;
        }

        try
        {
            return Volatile.Read(ref _standaloneTypes) is { } cached ? (string?[])cached.Clone() : DescribeSource(resolve, active);
        }
        finally
        {
            _ = active.Remove(this);
        }
    }

    /// <summary>Projects a single source or a chain of declared join inputs.</summary>
    /// <param name="resolve">Catalog lookup.</param>
    /// <param name="active">Current view path.</param>
    /// <returns>Resolved declarations when available.</returns>
    private string?[]? DescribeSource(Func<string, ISqlSource?> resolve, HashSet<SqlView> active)
    {
        var joins = SqlJoinChain.Locate(definition);
        var statement = SqlGrammar.Match(joins is null ? definition : definition[..joins[1]]);
        if (!statement.Success)
        {
            return DescribeStandalone();
        }

        if (statement.Groups["args"].Success)
        {
            return null;
        }

        if (statement.Groups["right"].Success)
        {
            return SqlViewJoinTypes.Project(definition, statement, joins, names.Length, name => ResolveJoinTypes(name, resolve, active));
        }

        var source = resolve(statement.Groups["table"].Value);
        if (source is SqlTable table)
        {
            return SqlTableSource.DeclaredTypes(names.Length, new(table.Layout, statement), describeView: true);
        }

        return source is SqlView view && view.DeclaredTypes(resolve, active) is { } types
            ? SqlViewTypes.Project(names.Length, statement, ((ITableState)view).ColumnNames, types)
            : null;
    }

    /// <summary>Binds consumers after the view's complete output metadata is available.</summary>
    /// <param name="input">Resolved view definition.</param>
    /// <param name="statement">Consumer projection.</param>
    /// <param name="catalog">Current catalog scope.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Projected view rows.</returns>
    private SqlResult BindInput(SqlResult input, Match statement, in SqlCatalog catalog, CancellationToken cancellationToken) =>
        All.IsMatch(statement.Value) && names.AsSpan().SequenceEqual(input.Names)
            ? input
            : SqlExtensions.Bind(input.Rows, statement, SqlVirtualColumns.Columns(input, names), cancellationToken, queries: SqlSubqueries.Create(null, null, null, catalog.Bindings));

    /// <summary>Checks whether delegating a projection preserves the public schema.</summary>
    /// <param name="columns">Source schema in this snapshot.</param>
    /// <returns>Whether every visible label and position is unchanged.</returns>
    private bool Matches(SqlColumn[] columns)
    {
        if (columns.Length != names.Length)
        {
            return false;
        }

        for (var index = 0; index < columns.Length; index++)
        {
            if (!columns[index].Name.Equals(names[index], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}

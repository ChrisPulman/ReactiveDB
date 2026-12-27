// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Maps qualified relations to statement-local sources captured during binding.</summary>
/// <param name="bindings">Immutable set of attached handles.</param>
/// <param name="primary">Primary snapshot.</param>
/// <param name="selection">Optional active catalog and schema.</param>
internal sealed partial class SqlAttachmentRoute(Dictionary<string, SqlAttachedDatabase> bindings, DatabaseSnapshot primary, SqlCatalogSelection? selection = null)
{
    /// <summary>Committed snapshot per referenced handle.</summary>
#if NET11_0_OR_GREATER
    private readonly Dictionary<ISqlReturningExecutor, DatabaseSnapshot> _snapshots = [with(ReferenceEqualityComparer.Instance)];
#else
    private readonly Dictionary<ISqlReturningExecutor, DatabaseSnapshot> _snapshots = new(ReferenceEqualityComparer.Instance);
#endif

    /// <summary>Bound relation tokens.</summary>
    private readonly Dictionary<string, ISqlSource> _sources = SqlSession.CreateRegistry<ISqlSource>();

    /// <summary>Next candidate relation number.</summary>
    private int _next;

    /// <summary>Gets the selected catalog alias, when explicitly set.</summary>
    internal string? Catalog => selection?.Catalog;

    /// <summary>Gets the selected search path, when explicitly set.</summary>
    internal string[]? Path => selection?.Path;

    /// <summary>Gets the captured snapshot used for unqualified statement binding.</summary>
    internal DatabaseSnapshot Active => selection is null || selection.Catalog.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase)
        ? primary
        : Capture(selection.Database);

    /// <summary>Captures an explicitly attached source or defers to the primary binder.</summary>
    /// <param name="parts">Decoded name.</param>
    /// <param name="sql">Expanded query.</param>
    /// <returns>Statement-local relation identifier.</returns>
    internal string? Resolve(List<string> parts, string sql)
    {
        if (parts is not ([_, _] or [_, _, _]))
        {
            return null;
        }

        var snapshot = ExplicitSnapshot(parts[0]);
        if (snapshot is null)
        {
            return null;
        }

        var name = parts switch
        {
            [_, var schema, var relation] when schema.Equals("information_schema", StringComparison.OrdinalIgnoreCase) => $"information_schema.{relation}",
            [_, var schema, var table] => SqlSchemaNames.Key(schema, table),
            _ => parts[1],
        };
        var source = bindings.TryGetValue(parts[0], out var attached)
            ? attached.Resolve(name, snapshot)
            : snapshot.ResolveSource(name);
        string key;
        do
        {
            key = $"__rx_catalog_{_next}";
            _next++;
        }
        while (primary.Tables.ContainsKey(key) || Active.Tables.ContainsKey(key) || sql.Contains(key, StringComparison.OrdinalIgnoreCase));

        _sources.Add(key, source is SqlView ? new SqlAttachedSource(snapshot, source) : source);
        return key;
    }

    /// <summary>Routes captured tokens without changing primary resolution.</summary>
    /// <param name="fallback">Primary resolver.</param>
    /// <returns>Composite resolver.</returns>
    internal Func<string, ISqlSource> Wrap(Func<string, ISqlSource> fallback) =>
        name => _sources.TryGetValue(name, out var source) ? source : ResolveMetadata(name, fallback);

    /// <summary>Resolves an explicit catalog while retaining access to the original primary snapshot.</summary>
    /// <param name="catalog">Catalog alias.</param>
    /// <returns>Captured snapshot, or null when the prefix is a local schema.</returns>
    internal DatabaseSnapshot? ExplicitSnapshot(string catalog)
    {
        if (catalog.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase))
        {
            return primary;
        }

        return bindings.TryGetValue(catalog, out var database) ? Capture(database) : null;
    }

    /// <summary>Attaches the statement route only to connection-scoped metadata sources.</summary>
    /// <param name="name">Requested source name.</param>
    /// <param name="fallback">Selected catalog resolver.</param>
    /// <returns>The bound relation.</returns>
    private ISqlSource ResolveMetadata(string name, Func<string, ISqlSource> fallback)
    {
        if (!name.StartsWith("information_schema.reactivedb_", StringComparison.OrdinalIgnoreCase))
        {
            return selection?.Database.Live is not null
                ? selection.Database.Resolve(name, Active)
                : fallback(name);
        }

        var snapshot = Active;
        return new SqlInformation(name, snapshot.Tables, snapshot.Sequences, snapshot.Definitions) { Discovery = this };
    }
}

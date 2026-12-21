// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Maps qualified relations to statement-local sources captured during binding.</summary>
/// <param name="bindings">Immutable set of attached handles.</param>
/// <param name="primary">Primary snapshot.</param>
internal sealed class SqlAttachmentRoute(Dictionary<string, SqlAttachedDatabase> bindings, DatabaseSnapshot primary)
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

    /// <summary>Captures an explicitly attached source or defers to the primary binder.</summary>
    /// <param name="parts">Decoded name.</param>
    /// <param name="sql">Expanded query.</param>
    /// <returns>Statement-local relation identifier.</returns>
    internal string? Resolve(List<string> parts, string sql)
    {
        if (parts is not ([_, _] or [_, _, _]) || !bindings.TryGetValue(parts[0], out var database))
        {
            return null;
        }

        ref var snapshot = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_snapshots, database.Executor, out _);
        snapshot ??= database.Current;

        var name = parts is [_, var schema, var table] ? SqlSchemaNames.Key(schema, table) : parts[1];
        var source = snapshot.ResolveSource(name);
        string key;
        do
        {
            key = $"__rx_catalog_{_next}";
            _next++;
        }
        while (primary.Tables.ContainsKey(key) || sql.Contains(key, StringComparison.OrdinalIgnoreCase));

        _sources.Add(key, source is SqlView ? new SqlAttachedSource(snapshot, source) : source);
        return key;
    }

    /// <summary>Routes captured tokens without changing primary resolution.</summary>
    /// <param name="fallback">Primary resolver.</param>
    /// <returns>Composite resolver.</returns>
    internal Func<string, ISqlSource> Wrap(Func<string, ISqlSource> fallback) =>
        name => _sources.TryGetValue(name, out var source) ? source : fallback(name);
}

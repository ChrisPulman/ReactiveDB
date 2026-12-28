// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Authorization for one statement against a captured catalog policy.</summary>
/// <param name="principal">Authenticated principal.</param>
/// <param name="snapshot">Captured authorization catalog.</param>
/// <param name="path">Session schema search path.</param>
internal sealed class SqlPermissionContext(string principal, DatabaseSnapshot snapshot, string[] path)
{
    /// <summary>Ambient statement authorization.</summary>
    private static readonly AsyncLocal<SqlPermissionContext?> Active = new();

    /// <summary>Audit correlation for this statement.</summary>
    private readonly SqlTransactionContext _audit = new();

    /// <summary>Gets the ambient statement authorization.</summary>
    internal static SqlPermissionContext? Current => Active.Value;

    /// <summary>Gets the authenticated principal.</summary>
    internal string Principal => principal;

    /// <summary>Gets the session schema search path.</summary>
    internal string[] Path => path;

    /// <summary>Gets the captured immutable security policy.</summary>
    internal SqlSecurityCatalog Policy => snapshot.Definitions.Security;

    /// <summary>Checks whether a function is a native SQL function.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The operation result.</returns>
    internal static bool IsNativeFunction(string name)
    {
        foreach (var row in SqlBuiltInFunctions.Rows(CancellationToken.None))
        {
            if (((string)row[3]!).Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Temporarily suspends caller authorization for a pinned owner view.</summary>
    /// <returns>The restoring authorization scope.</returns>
    internal static Scope Suspend() => new(null);

    /// <summary>Enters this statement authorization scope.</summary>
    /// <returns>The restoring authorization scope.</returns>
    internal Scope Enter() => new(this);

    /// <summary>Requires database connection permission.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Connect() => Require(SqlSecurityObjectKind.Database, SqlInformation.Catalog, SqlPrivilege.Connect);

    /// <summary>Checks that authorization remains current before delivering rows.</summary>
    /// <param name="live">Live.</param>
    /// <exception cref="UnauthorizedAccessException">The live policy differs from the captured policy.</exception>
    internal void Delivery(DatabaseSnapshot live)
    {
        if (ReferenceEquals(Policy, live.Definitions.Security))
        {
            return;
        }

        Audit(live.Definitions.Security, Guid.Empty, false);
        throw new UnauthorizedAccessException("SQL access changed during result delivery.");
    }

    /// <summary>Requires and audits one object privilege.</summary>
    /// <param name="kind">Kind.</param>
    /// <param name="name">Name.</param>
    /// <param name="privilege">Privilege.</param>
    internal void Require(SqlSecurityObjectKind kind, string name, SqlPrivilege privilege)
    {
        var allowed = Policy.Allows(principal, kind, name, privilege);
        Audit(Policy, Policy.Identity(kind, name), allowed);
        if (!allowed)
        {
            throw SqlSecurityCatalog.Denied();
        }
    }

    /// <summary>Requires schema usage and relation permission.</summary>
    /// <param name="name">Name.</param>
    /// <param name="table">Table.</param>
    /// <param name="privilege">Privilege.</param>
    internal void Relation(string name, ITableState table, SqlPrivilege privilege)
    {
        if (SqlSchemaNames.IsTemporary(name))
        {
            throw SqlSecurityCatalog.Denied();
        }

        Require(SqlSecurityObjectKind.Schema, SqlSchemaNames.Present(name).Schema, SqlPrivilege.Usage);
        Require(table is SqlView ? SqlSecurityObjectKind.View : SqlSecurityObjectKind.Table, name, privilege);
    }

    /// <summary>Resolves a relation under the captured authorization policy.</summary>
    /// <param name="name">Name.</param>
    /// <param name="tables">Tables.</param>
    /// <param name="definitions">Definitions.</param>
    /// <returns>The operation result.</returns>
    internal ISqlSource Resolve(string name, ImmutableDictionary<string, ITableState> tables, SqlDefinitions definitions)
    {
        foreach (var candidate in new[] { name, SqlQuotedNames.DecodeKey(name), SqlQuotedNames.Encode(name) })
        {
            if (!tables.TryGetValue(candidate, out var table))
            {
                continue;
            }

            Relation(candidate, table, SqlPrivilege.Select);
            return table is SqlView view && Policy.IsOwnerView(candidate)
                ? new SqlOwnerViewSource(view, tables)
                : table;
        }

        if (name.StartsWith("information_schema.", StringComparison.OrdinalIgnoreCase))
        {
            return Metadata(name, tables, definitions);
        }

        throw SqlSecurityCatalog.Denied();
    }

    /// <summary>Requires permission to invoke a stored macro.</summary>
    /// <param name="macro">Macro.</param>
    /// <param name="macros">Macros.</param>
    internal void Macro(SqlMacro macro, ImmutableDictionary<string, SqlMacro> macros)
    {
        foreach (var pair in macros)
        {
            if (!ReferenceEquals(pair.Value, macro))
            {
                continue;
            }

            Require(SqlSecurityObjectKind.Schema, SqlSchemaNames.Present(pair.Key).Schema, SqlPrivilege.Usage);
            Require(SqlSecurityObjectKind.Macro, pair.Key, SqlPrivilege.Execute);
            return;
        }

        throw SqlSecurityCatalog.Denied();
    }

    /// <summary>Requires permission to invoke a native function.</summary>
    /// <param name="name">Name.</param>
    internal void Function(string name)
    {
        if (SqlSequenceBindings.IsFunction(name) || name.StartsWith("reactivedb_", StringComparison.OrdinalIgnoreCase))
        {
            throw SqlSecurityCatalog.Denied();
        }

        Require(SqlSecurityObjectKind.Function, name, SqlPrivilege.Execute);
    }

    /// <summary>Builds metadata containing only authorized objects.</summary>
    /// <param name="name">Name.</param>
    /// <param name="tables">Tables.</param>
    /// <param name="definitions">Definitions.</param>
    /// <returns>The operation result.</returns>
    private SqlInformation Metadata(string name, ImmutableDictionary<string, ITableState> tables, SqlDefinitions definitions)
    {
        var leaf = name["information_schema.".Length..].ToUpperInvariant();
        if (leaf is not ("TABLES" or "COLUMNS" or "SCHEMATA" or "REACTIVEDB_TABLES" or "REACTIVEDB_COLUMNS" or "REACTIVEDB_FUNCTIONS"))
        {
            throw SqlSecurityCatalog.Denied();
        }

        var visible = tables.ToBuilder();
        foreach (var pair in tables)
        {
            if (!VisibleRelation(pair.Key, pair.Value))
            {
                _ = visible.Remove(pair.Key);
            }
        }

        var filtered = definitions with
        {
            Schemas = VisibleSchemas(definitions),
            Macros = VisibleMacros(definitions),
            TemporaryMacros = SqlDefinitions.Empty.TemporaryMacros,
        };
        return new(name, visible.ToImmutable(), SqlSequence.Empty, filtered);
    }

    /// <summary>Filters schemas by usage permission.</summary>
    /// <param name="definitions">Captured definitions.</param>
    /// <returns>Visible schema names.</returns>
    private ImmutableHashSet<string> VisibleSchemas(SqlDefinitions definitions)
    {
        var schemas = definitions.Schemas.ToBuilder();
        foreach (var schema in definitions.Schemas)
        {
            if (!Policy.Allows(principal, SqlSecurityObjectKind.Schema, SqlQuotedNames.Decode(schema), SqlPrivilege.Usage))
            {
                _ = schemas.Remove(schema);
            }
        }

        return schemas.ToImmutable();
    }

    /// <summary>Filters stored macros by invocation permission.</summary>
    /// <param name="definitions">Captured definitions.</param>
    /// <returns>Visible macro definitions.</returns>
    private ImmutableDictionary<string, SqlMacro> VisibleMacros(SqlDefinitions definitions)
    {
        var macros = definitions.Macros.ToBuilder();
        foreach (var key in definitions.Macros.Keys)
        {
            if (!Policy.Allows(principal, SqlSecurityObjectKind.Schema, SqlSchemaNames.Present(key).Schema, SqlPrivilege.Usage)
                || !Policy.Allows(principal, SqlSecurityObjectKind.Macro, key, SqlPrivilege.Execute))
            {
                _ = macros.Remove(key);
            }
        }

        return macros.ToImmutable();
    }

    /// <summary>Checks whether a relation can appear in metadata.</summary>
    /// <param name="name">Name.</param>
    /// <param name="table">Table.</param>
    /// <returns>The operation result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool VisibleRelation(string name, ITableState table) =>
        !SqlSchemaNames.IsTemporary(name)
        && Policy.Allows(principal, SqlSecurityObjectKind.Schema, SqlSchemaNames.Present(name).Schema, SqlPrivilege.Usage)
        && Policy.Allows(principal, table is SqlView ? SqlSecurityObjectKind.View : SqlSecurityObjectKind.Table, name, SqlPrivilege.Select);

    /// <summary>Records the outcome of an authorization check.</summary>
    /// <param name="policy">Policy.</param>
    /// <param name="identity">Identity.</param>
    /// <param name="allowed">Allowed.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Audit(SqlSecurityCatalog policy, Guid identity, bool allowed) =>
        snapshot.RandomState.ActiveLog?.Completed(
            _audit,
            "security",
            string.Create(
                CultureInfo.InvariantCulture,
                $"principal={SqlQuotedNames.Encode(principal)} revision={policy.Revision} result={(allowed ? "allowed" : "denied")} object={identity:D}"));

    /// <summary>Restores the previous ambient authorization after a scope exits.</summary>
    internal readonly record struct Scope : IDisposable
    {
        /// <summary>Authorization restored when the scope exits.</summary>
        private readonly SqlPermissionContext? _previous;

        /// <summary>Whether this scope changed ambient authorization.</summary>
        private readonly bool _entered;

        /// <summary>Initializes a new instance of the <see cref="Scope"/> struct.</summary>
        /// <param name="context">Context.</param>
        internal Scope(SqlPermissionContext? context)
        {
            _previous = Active.Value;
            _entered = true;
            Active.Value = context;
        }

        /// <summary>Restores the previous authorization scope.</summary>
        public void Dispose()
        {
            if (!_entered)
            {
                return;
            }

            Active.Value = _previous;
        }
    }
}

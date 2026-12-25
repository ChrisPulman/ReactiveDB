// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Where new entries of a source can be created.</summary>
/// <param name="Database">Attached database, or null for the main one.</param>
/// <param name="Schemas">Schemas with the suggested one first, or an empty list when the source has none.</param>
internal sealed record DesignPlace(string? Database, IReadOnlyList<string> Schemas)
{
    /// <summary>Gets the suggested schema, or null when the source has none.</summary>
    internal string? Schema => Schemas.Count == 0 ? null : Schemas[0];

    /// <summary>Lists the schemas that can hold a new entry.</summary>
    /// <param name="session">Source.</param>
    /// <param name="near">Entry whose place is suggested, or null.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The place.</returns>
    internal static async Task<DesignPlace> ReadAsync(IDataSession session, CatalogItem? near, CancellationToken cancellationToken)
    {
        // Another database that is only readable cannot get new entries, so the main one is suggested.
        var scope = near is { IsReadOnly: true, Database: not null } ? null : DesignCatalog.Scope(near);
        var names = new List<string>();
        foreach (var schema in await DesignCatalog.SchemasAsync(session, scope?.Database, cancellationToken).ConfigureAwait(false))
        {
            names.Add(schema.Name);
        }

        var first = scope is { Kind: CatalogKind.Schema } ? scope.Name : await CurrentAsync(session, cancellationToken).ConfigureAwait(false);
        first ??= names.Contains(NativeReader.MainSchema) ? NativeReader.MainSchema : null;
        if (first is not null)
        {
            _ = names.Remove(first);
            names.Insert(0, first);
        }

        return new(scope?.Database, names);
    }

    /// <summary>Reads the schema that a server uses for names without a schema.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The schema, or null when the source has none.</returns>
    internal static async Task<string?> CurrentAsync(IDataSession session, CancellationToken cancellationToken)
    {
        var function = session.Dialect switch
        {
            _ when session.Dialect == SqlDialects.PostgreSql => "current_schema()",
            _ when session.Dialect == SqlDialects.MySql => "DATABASE()",
            _ when session.Dialect == SqlDialects.SqlServer => "SCHEMA_NAME()",
            _ => null,
        };
        if (session is not ProviderSession server || function is null)
        {
            return null;
        }

        string? schema = null;
        await foreach (var row in server.RowsAsync($"SELECT {function}", null, cancellationToken).ConfigureAwait(false))
        {
            schema ??= row[0] as string;
        }

        return schema;
    }

    /// <summary>Names a new entry.</summary>
    /// <param name="kind">Kind of entry.</param>
    /// <param name="name">Name.</param>
    /// <param name="schema">Chosen schema, or null for the suggested one.</param>
    /// <returns>The entry.</returns>
    internal CatalogItem Item(CatalogKind kind, string name, string? schema = null) => new(kind, name, string.IsNullOrEmpty(schema) ? Schema : schema, null, Database);
}

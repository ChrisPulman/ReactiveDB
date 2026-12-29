// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>The names that a statement can use without qualification.</summary>
/// <param name="Catalog">Selected attached database, or null for the primary one.</param>
/// <param name="Schema">Selected schema.</param>
/// <param name="Tables">Names in the selected schema, read only when it is not the main schema.</param>
/// <param name="Temporary">Temporary relations and macros visible to this editor.</param>
internal sealed record NativeScope(string? Catalog, string Schema, IReadOnlySet<string> Tables, IReadOnlySet<string> Temporary)
{
    /// <summary>Schema that needs no qualification.</summary>
    internal const string MainSchema = "main";

    /// <summary>Name that always refers to the primary database.</summary>
    internal const string PrimaryCatalog = "reactivedb";

    /// <summary>Gets the scope of a new editor.</summary>
    internal static NativeScope Primary { get; } = new(null, MainSchema, new HashSet<string>(), new HashSet<string>());

    /// <summary>Gets a value indicating whether unqualified names refer to the main schema of the database.</summary>
    internal bool IsMain => Schema is MainSchema;

    /// <summary>Gets the name shown to the user.</summary>
    internal string Display => Catalog is null ? $"schema '{Schema}'" : $"schema '{Schema}' of '{Catalog}'";

    /// <summary>Reads the current selection of a connection.</summary>
    /// <param name="connection">Connection of one editor.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The selection without table names.</returns>
    internal static async ValueTask<NativeScope> ReadAsync(DatabaseConnection connection, CancellationToken cancellationToken)
    {
        const string sql = "SELECT current_database() AS catalog_name, current_schema() AS schema_name";
        var scope = Primary;
        await foreach (var row in connection.QuerySql(sql, cancellationToken).ConfigureAwait(false))
        {
            var catalog = (string)row["catalog_name"]!;
            scope = new(catalog is PrimaryCatalog ? null : catalog, (string)row["schema_name"]!, Primary.Tables, Primary.Temporary);
        }

        return scope;
    }

    /// <summary>Reads temporary names and, outside the main schema, names in the selected schema.</summary>
    /// <param name="snapshot">State of the selected database.</param>
    /// <param name="connection">Editor connection that owns temporary tables.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The selection with current names.</returns>
    internal async ValueTask<NativeScope> WithNamesAsync(DatabaseSnapshot snapshot, DatabaseConnection connection, CancellationToken cancellationToken)
    {
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var temporary = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await foreach (var row in connection.QuerySql("SHOW ALL TABLES", cancellationToken).ConfigureAwait(false))
        {
            if (row["temporary"] is true)
            {
                _ = temporary.Add((string)row["name"]!);
            }
        }

        await foreach (var row in connection.QuerySql("SELECT function_name FROM reactivedb_functions() WHERE temporary = true", cancellationToken).ConfigureAwait(false))
        {
            _ = temporary.Add((string)row["function_name"]!);
        }

        if (!IsMain)
        {
            await foreach (var row in snapshot.QuerySql("SHOW ALL TABLES", cancellationToken).ConfigureAwait(false))
            {
                if (row["temporary"] is not true && row["schema"] is string schema && schema.Equals(Schema, StringComparison.OrdinalIgnoreCase))
                {
                    _ = tables.Add((string)row["name"]!);
                }
            }
        }

        return this with { Tables = tables, Temporary = temporary };
    }
}

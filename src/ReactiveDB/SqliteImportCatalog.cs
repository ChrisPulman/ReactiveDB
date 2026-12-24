// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Selects user tables from a SQLite snapshot catalog for import.</summary>
internal static class SqliteImportCatalog
{
    /// <summary>Resolves requested tables while retaining catalog encounter order.</summary>
    /// <param name="source">Source snapshot.</param>
    /// <param name="tables">Requested names, or an empty list for every user table.</param>
    /// <param name="token">Catalog enumeration cancellation.</param>
    /// <returns>Selected tables and explicit index candidates in catalog order.</returns>
    /// <exception cref="ArgumentException">A requested name is duplicated.</exception>
    /// <exception cref="InvalidDataException">Names are unknown or catalog table names are ambiguous.</exception>
    /// <exception cref="NotSupportedException">A selected table has no physical storage.</exception>
    /// <exception cref="InvalidOperationException">No user tables are selected.</exception>
    internal static async ValueTask<(SqliteSchemaEntry[] Tables, List<SqliteSchemaEntry> Indexes)> SelectAsync(SqliteSnapshot source, IReadOnlyList<string> tables, CancellationToken token)
    {
        var requested = Requests(tables);
        var all = requested.Count == 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var selected = new List<SqliteSchemaEntry>();
        var indexes = new List<SqliteSchemaEntry>();
        var cursor = source.ReadSchemaAsync(token).GetAsyncEnumerator(token);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var entry = cursor.Current;
                if (entry.Sql is not null && entry.Type.Equals("index", StringComparison.OrdinalIgnoreCase))
                {
                    indexes.Add(entry);
                    continue;
                }

                if (!IsUserTable(entry))
                {
                    continue;
                }

                if (!names.Add(entry.Name))
                {
                    throw new InvalidDataException("SQLite catalog contains ambiguous table names.");
                }

                if (!all && !requested.Remove(entry.Name))
                {
                    continue;
                }

                Validate(entry);
                selected.Add(entry);
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        if (requested.Count != 0)
        {
            throw new InvalidDataException("A requested SQLite table does not exist.");
        }

        if (selected.Count == 0)
        {
            throw new InvalidOperationException("No SQLite user tables were selected for import.");
        }

        return (selected.ToArray(), indexes);
    }

    /// <summary>Collects requested names with SQLite case-insensitive matching.</summary>
    /// <param name="tables">Requested table names.</param>
    /// <returns>Unique requested names.</returns>
    /// <exception cref="ArgumentException">A name is requested more than once.</exception>
    private static HashSet<string> Requests(IReadOnlyList<string> tables)
    {
        var requested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in tables)
        {
            if (!requested.Add(name))
            {
                throw new ArgumentException("SQLite table requests must be unique.", nameof(tables));
            }
        }

        return requested;
    }

    /// <summary>Recognizes noninternal table catalog rows.</summary>
    /// <param name="entry">Catalog row.</param>
    /// <returns>Whether the row describes a user table.</returns>
    private static bool IsUserTable(SqliteSchemaEntry entry) =>
        entry.Type.Equals("table", StringComparison.OrdinalIgnoreCase) && !entry.Name.StartsWith("sqlite_", StringComparison.OrdinalIgnoreCase);

    /// <summary>Validates a selected table and its physical storage.</summary>
    /// <param name="entry">Selected catalog row.</param>
    /// <exception cref="NotSupportedException">The selected table is rootless or virtual.</exception>
    private static void Validate(SqliteSchemaEntry entry)
    {
        SqliteImportSchema.ValidateName(entry.Name);
        if (entry.RootPage == 0)
        {
            throw new NotSupportedException("Virtual or rootless SQLite tables cannot be imported.");
        }
    }
}

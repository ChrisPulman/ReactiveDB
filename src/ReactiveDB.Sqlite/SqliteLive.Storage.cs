// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Reads SQLite storage metadata through a live connection.</summary>
public static partial class SqliteLive
{
    /// <summary>Result names in command order.</summary>
    private static readonly string[] StorageNames = ["page_size", "page_count", "free_pages", "schema_version", "user_version", "application_id"];

    /// <summary>Reads page and version metadata for a SQLite schema.</summary>
    /// <param name="database">Live relational database.</param>
    /// <param name="schema">SQLite schema name.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>A single row with page_size, page_count, free_pages, schema_version, user_version and application_id.</returns>
    /// <exception cref="ArgumentNullException">The database or schema is null.</exception>
    /// <exception cref="ArgumentException">The schema name is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> StorageAsync(
        RelationalDatabase database,
        string schema,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var name = Quote(schema);
        var sql = $"PRAGMA {name}.page_size;PRAGMA {name}.page_count;PRAGMA {name}.freelist_count;"
            + $"PRAGMA {name}.schema_version;PRAGMA {name}.user_version;PRAGMA {name}.application_id";
        return ReadStorageAsync(database, sql, cancellationToken);
    }

    /// <summary>Reads all metadata using one connection and one command.</summary>
    /// <param name="database">Live relational database.</param>
    /// <param name="sql">Generated schema-qualified command.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>A detached row of counters.</returns>
    /// <exception cref="InvalidDataException">A required counter was unavailable.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadStorageAsync(
        RelationalDatabase database,
        string sql,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var source = database.CreateCatalogSource();
        await using var command = source.CreateCommand(sql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var result = new Dictionary<string, object?>(StorageNames.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var field in StorageNames)
        {
            if (result.Count != 0 && !await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidDataException($"SQLite did not return a result set for {field}.");
            }

            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false) || await reader.IsDBNullAsync(0, cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidDataException($"SQLite did not return a value for {field}.");
            }

            result.Add(field, reader.GetInt64(0));
        }

        yield return result;
    }
}

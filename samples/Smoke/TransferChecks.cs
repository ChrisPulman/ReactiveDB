// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Native AOT checks for SQL COPY, EXPORT DATABASE and IMPORT DATABASE.</summary>
internal static class TransferChecks
{
    /// <summary>Rows in the transfer table.</summary>
    private const long Rows = 2;

    /// <summary>Round-trips a table through every COPY format and a database export.</summary>
    /// <param name="directory">Existing temporary output directory.</param>
    /// <returns>Whether every transfer matched.</returns>
    internal static async Task<bool> VerifyAsync(string directory)
    {
        var root = Directory.CreateDirectory(Path.Combine(directory, "transfer")).FullName;
        var source = new Database { FileTransferRoot = root };
        _ = await source.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, label VARCHAR, day DATE, payload BLOB)", CancellationToken.None).ConfigureAwait(false);
        _ = await source.ExecuteSqlAsync("""INSERT INTO items VALUES (1, 'a,"b"', DATE '2024-02-29', BLOB '\x00\xff'), (2, NULL, NULL, NULL)""", CancellationToken.None).ConfigureAwait(false);
        foreach (var format in (string[])["csv", "json", "parquet"])
        {
            if (await source.ExecuteSqlAsync($"COPY items TO 'items.{format}'", CancellationToken.None).ConfigureAwait(false) != Rows)
            {
                return false;
            }

            var target = new Database { FileTransferRoot = root };
            _ = await target.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, label VARCHAR, day DATE, payload BLOB)", CancellationToken.None).ConfigureAwait(false);
            if (await target.ExecuteSqlAsync($"COPY items FROM 'items.{format}'", CancellationToken.None).ConfigureAwait(false) != Rows
                || !await SameAsync(source, target).ConfigureAwait(false))
            {
                return false;
            }
        }

        var imported = new Database { FileTransferRoot = root };
        return await source.ExecuteSqlAsync("EXPORT DATABASE 'export' (FORMAT parquet)", CancellationToken.None).ConfigureAwait(false) == Rows
            && await imported.ExecuteSqlAsync("IMPORT DATABASE 'export'", CancellationToken.None).ConfigureAwait(false) == Rows
            && await SameAsync(source, imported).ConfigureAwait(false);
    }

    /// <summary>Compares the items table in two databases.</summary>
    /// <param name="left">Expected database.</param>
    /// <param name="right">Actual database.</param>
    /// <returns>Whether both tables hold equal rows.</returns>
    private static async Task<bool> SameAsync(Database left, Database right)
    {
        const string query = "SELECT id, label, day, payload FROM items ORDER BY id";
        var expected = await left.Current.QuerySql(query, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        var actual = await right.Current.QuerySql(query, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (expected.Length != actual.Length)
        {
            return false;
        }

        for (var index = 0; index < expected.Length; index++)
        {
            foreach (var pair in expected[index])
            {
                if (!Equals(pair.Value, actual[index][pair.Key]))
                {
                    return false;
                }
            }
        }

        return true;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks compressed text COPY through the Native AOT package consumer.</summary>
internal static class TextCompressionChecks
{
    /// <summary>Round trips CSV gzip and JSON Zstandard using compound filename suffixes.</summary>
    /// <returns>Completion of compressed text verification.</returns>
    internal static async Task VerifyAsync()
    {
        var root = Directory.CreateTempSubdirectory("reactivedb-text-compression-");
        var token = CancellationToken.None;
        try
        {
            var database = new Database { FileTransferRoot = root.FullName };
            _ = await database.ExecuteSqlAsync("CREATE TABLE compression_source (id INTEGER, label VARCHAR)", token).ConfigureAwait(false);
            _ = await database.ExecuteSqlAsync("INSERT INTO compression_source VALUES (1, 'alpha,beta'), (2, NULL)", token).ConfigureAwait(false);
            await RoundTripAsync(database, "readings.csv.gz", "csv_recovered").ConfigureAwait(false);
            await RoundTripAsync(database, "readings.json.zst", "json_recovered").ConfigureAwait(false);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Checks suffix-selected serialization and compression without explicit format options.</summary>
    /// <param name="database">Host-rooted database.</param>
    /// <param name="filename">Compound text and compression suffix.</param>
    /// <param name="target">Independent typed import table.</param>
    /// <returns>Completion of one format round trip.</returns>
    /// <exception cref="InvalidOperationException">COPY counts or typed values differ from the source.</exception>
    private static async Task RoundTripAsync(Database database, string filename, string target)
    {
        const long expectedCount = 2L;
        const int expectedRows = 2;
        const int lastId = 2;
        var token = CancellationToken.None;
        var written = await database.ExecuteSqlAsync($"COPY compression_source TO '{filename}'", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE {target} (id INTEGER, label VARCHAR)", token).ConfigureAwait(false);
        var read = await database.ExecuteSqlAsync($"COPY {target} FROM '{filename}'", token).ConfigureAwait(false);
        if (written != expectedCount || read != expectedCount)
        {
            throw new InvalidOperationException("Compressed text COPY row count smoke failed.");
        }

        var rows = await database.Current.QuerySql($"SELECT id, label FROM {target} ORDER BY id", token).ToArrayAsync(token).ConfigureAwait(false);
        if (rows.Length != expectedRows || rows[0]["id"] is not 1 || rows[0]["label"] is not "alpha,beta"
            || rows[1]["id"] is not lastId || rows[1]["label"] is not null)
        {
            throw new InvalidOperationException("Compressed text COPY value smoke failed.");
        }
    }
}

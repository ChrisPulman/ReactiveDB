// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks host-rooted file SQL in the published Native AOT consumer.</summary>
internal static class FileQueryChecks
{
    /// <summary>Verifies recursive Hive CSV discovery and JSON filename metadata.</summary>
    /// <returns>Completion of file query verification.</returns>
    /// <exception cref="InvalidOperationException">A discovered row or filename is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const int expectedRows = 2;
        const string jsonName = "reading.json";
        var directory = Directory.CreateTempSubdirectory("reactivedb-file-query-");
        var token = CancellationToken.None;
        try
        {
            var first = Directory.CreateDirectory(Path.Combine(directory.FullName, "hive", "region=north"));
            var second = Directory.CreateDirectory(Path.Combine(directory.FullName, "hive", "region=south"));
            await File.WriteAllTextAsync(Path.Combine(first.FullName, "first.csv"), "id\n1\n", token).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(second.FullName, "second.csv"), "id\n2\n", token).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, jsonName), "[{\"id\":7}]", token).ConfigureAwait(false);
            var database = new Database { FileTransferRoot = directory.FullName };
            var csv = await database.QueryFilesSqlAsync(
                "SELECT region FROM read_csv('hive/**/*.csv', header=true, hive_partitioning=true)",
                token).ToArrayAsync(token).ConfigureAwait(false);
            var json = await database.QueryFilesSqlAsync(
                "SELECT filename FROM read_json_auto('reading.json', filename=true)",
                token).SingleAsync(token).ConfigureAwait(false);
            if (csv.Length != expectedRows
                || !Array.Exists(csv, static row => row["region"] is "north")
                || !Array.Exists(csv, static row => row["region"] is "south")
                || json["filename"] is not string filename
                || !Path.GetFileName(filename).Equals(jsonName, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Host-rooted file query smoke failed.");
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}

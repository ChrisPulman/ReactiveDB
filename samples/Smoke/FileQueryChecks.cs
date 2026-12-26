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

            await VerifyPartitionsAsync(database, directory.FullName, token).ConfigureAwait(false);
            await VerifyParquetMetadataAsync(database, directory.FullName, token).ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Verifies that a typed partition filter does not open the files of another partition.</summary>
    /// <param name="database">Database with a granted directory.</param>
    /// <param name="root">Granted directory.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Completion of partition verification.</returns>
    /// <exception cref="InvalidOperationException">The filter returned the wrong rows.</exception>
    private static async Task VerifyPartitionsAsync(Database database, string root, CancellationToken token)
    {
        const long selected = 2;
        var old = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "sales", "year=2025")).FullName, "data.csv");
        var current = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "sales", "year=2026")).FullName, "data.csv");
        await File.WriteAllTextAsync(old, "id\n1\n", token).ConfigureAwait(false);
        await File.WriteAllTextAsync(current, "id\n2\n", token).ConfigureAwait(false);
        await using var denied = new FileStream(old, FileMode.Open, FileAccess.ReadWrite, FileShare.None).ConfigureAwait(false);
        var row = await database.QueryFilesSqlAsync(
            "SELECT id FROM read_csv('sales/**/*.csv', hive_partitioning=true, hive_types={'year':'INTEGER'}) WHERE year = 2026",
            token).SingleAsync(token).ConfigureAwait(false);
        if (row["id"] is not selected)
        {
            throw new InvalidOperationException("Partition filter smoke failed.");
        }
    }

    /// <summary>Verifies that the metadata functions describe a file whose pages cannot be decoded.</summary>
    /// <param name="database">Database with a granted directory.</param>
    /// <param name="root">Granted directory.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Completion of metadata verification.</returns>
    /// <exception cref="InvalidOperationException">A metadata function returned the wrong rows.</exception>
    private static async Task VerifyParquetMetadataAsync(Database database, string root, CancellationToken token)
    {
        const long rowCount = 1;
        const int magicLength = 4;
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["id"] = 1 }];
        var options = new ParquetWriteOptions { KeyValueMetadata = [new("k", null), new("k", [1])] };
        await using var content = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), [ParquetField.Scalar("id", typeof(int))], content, options, token).ConfigureAwait(false);
        content.Position = 0;
        var column = (await Parquet.ReadColumnMetadataAsync(content, token).ConfigureAwait(false))[0];
        var bytes = content.ToArray();
        bytes.AsSpan(magicLength, checked((int)column.CompressedSize)).Fill(byte.MaxValue);
        await File.WriteAllBytesAsync(Path.Combine(root, "metadata.parquet"), bytes, token).ConfigureAwait(false);
        var file = await database.QueryFilesSqlAsync("SELECT file_name, num_rows FROM parquet_file_metadata('*.parquet')", token).SingleAsync(token).ConfigureAwait(false);
        var bound = await database.QueryFilesSqlAsync("SELECT stats_max_value FROM parquet_metadata('metadata.parquet')", token).SingleAsync(token).ConfigureAwait(false);
        var schema = await database.QueryFilesSqlAsync("SELECT sql_type FROM parquet_schema('metadata.parquet') WHERE name = 'id'", token).SingleAsync(token).ConfigureAwait(false);
        var keys = await database.QueryFilesSqlAsync("SELECT * FROM parquet_kv_metadata('metadata.parquet') ORDER BY ordinal", token).ToArrayAsync(token).ConfigureAwait(false);
        if (file["file_name"] is not "metadata.parquet" || file["num_rows"] is not rowCount
            || bound["stats_max_value"] is not "1" || schema["sql_type"] is not "INTEGER"
            || keys is not [var first, var second] || first["value"] is not null || second["value"] is not Blob)
        {
            throw new InvalidOperationException("Parquet metadata smoke failed.");
        }
    }
}

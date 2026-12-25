// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CSV dialect options cannot silently affect other local file readers.</summary>
public sealed class FileDialectScopeTests
{
    /// <summary>Rejects CSV-only options even when their explicit value equals the CSV default.</summary>
    /// <param name="reader">Non-CSV file reader.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("read_json")]
    [Arguments("read_ndjson")]
    [Arguments("read_json_objects")]
    [Arguments("read_parquet")]
    [Arguments("glob")]
    [Arguments("read_text")]
    [Arguments("read_blob")]
    public async Task CsvOptionsAreRejectedOutsideCsv(string reader)
    {
        var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "input"), "[]");
            var database = new Database { FileTransferRoot = root };
            string[] options =
            [
                "header=false", "all_varchar=false", "ignore_errors=false", "skip=0",
                "delim=','", "quote='\"'", "rejects_limit=0",
            ];
            foreach (var option in options)
            {
                var sql = $"SELECT * FROM {reader}('input', {option})";
                await Assert.That(async () => await database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Rejects a sample size for readers with a fixed layout.</summary>
    /// <param name="reader">File reader without schema inference.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("read_json_objects")]
    [Arguments("read_ndjson_objects")]
    [Arguments("read_parquet")]
    [Arguments("glob")]
    [Arguments("read_text")]
    [Arguments("read_blob")]
    public async Task SampleSizeRequiresInference(string reader)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("input"), "[]");
        var sql = $"SELECT * FROM {reader}('input', sample_size=1)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Invalid CSV character collisions and duplicate dialect aliases fail deterministically.</summary>
    /// <param name="options">Conflicting or invalid dialect declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("delim='|', quote='|'")]
    [Arguments("delim=',', sep=';'")]
    [Arguments("quote='\"', quote='|'")]
    [Arguments("delim=';;'")]
    [Arguments("quote='xx'")]
    public async Task InvalidCsvDialectFails(string options)
    {
        var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "input.csv"), "id\n1\n");
            var database = new Database { FileTransferRoot = root };
            await Assert.That(async () => await database.QueryFilesSqlAsync(
                $"SELECT * FROM read_csv('input.csv', {options})",
                CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

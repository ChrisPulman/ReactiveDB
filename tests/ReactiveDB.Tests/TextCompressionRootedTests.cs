// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies compressed table function discovery, replay and input limits.</summary>
public sealed class TextCompressionRootedTests
{
    /// <summary>Checks replay from a forward-only compressed source and a bounded discovery pass.</summary>
    /// <param name="file">Compressed file.</param>
    /// <param name="reader">Matching reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("rows.csv.zst", "read_csv_auto")]
    [Arguments("rows.json.gz", "read_json_auto")]
    public async Task ReadWithLimit(string file, string reader)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"COPY (SELECT 'alpha' AS label) TO '{file}'");
        var query = $"SELECT label FROM {reader}('{file}', max_decoded_bytes=1024)";
        var row = await root.Database.QueryFilesSqlAsync(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["label"]).IsEqualTo("alpha");
        var limited = $"SELECT label FROM {reader}('{file}', max_decoded_bytes=1)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(limited, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
    }

    /// <summary>Checks that compressed CSV schema inference can scan the full input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullSampling()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("COPY (SELECT 'alpha' AS label) TO 'full.csv.gz'");
        const string query = "SELECT label FROM read_csv('full.csv.gz', sample_size=-1, compression='auto')";
        var row = await root.Database.QueryFilesSqlAsync(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["label"]).IsEqualTo("alpha");
    }

    /// <summary>Rejects invalid options before opening non-text sources.</summary>
    /// <param name="source">Invalid reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("glob('*.csv', compression='gzip')")]
    [Arguments("read_parquet('a.parquet', max_decoded_bytes=1024)")]
    [Arguments("parquet_scan('a.parquet', compression='zstd')")]
    [Arguments("read_csv('a.csv', max_decoded_bytes=0)")]
    public async Task InvalidSettings(string source)
    {
        using var root = new TransferRoot();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM {source}", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks explicit text compression overrides and case-insensitive suffix detection.</summary>
public sealed class TextCompressionOverrideTests
{
    /// <summary>Independent CSV payload.</summary>
    private const string Csv = "id,label\n1,alpha\n";

    /// <summary>Projected label column.</summary>
    private const string LabelColumn = "label";

    /// <summary>Expected decoded label.</summary>
    private const string Label = "alpha";

    /// <summary>Uncompressed overrides suppress compressed suffixes for reads and writes.</summary>
    /// <param name="compression">Explicit uncompressed spelling.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("none")]
    [Arguments("uncompressed")]
    public async Task UncompressedOverrideIgnoresSuffix(string compression)
    {
        using var root = new TransferRoot();
        var database = root.Database;
        await File.WriteAllTextAsync(root.Combine("input.csv.gz"), Csv);
        var rows = await database.QueryFilesSqlAsync(
            $"SELECT label FROM read_csv('input.csv.gz', compression='{compression}')",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][LabelColumn]).IsEqualTo(Label);
        _ = await database.ExecuteSqlAsync("CREATE TABLE src (id INTEGER, label VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO src VALUES (1,'alpha')", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"COPY src TO 'output.csv.zst' (FORMAT csv, HEADER true, COMPRESSION {compression})", CancellationToken.None);
        var text = await File.ReadAllTextAsync(root.Combine("output.csv.zst"));
        await Assert.That(text.Replace("\r\n", "\n", StringComparison.Ordinal)).IsEqualTo(Csv);
    }

    /// <summary>Explicit gzip overrides a zstd suffix and auto recognizes an uppercase gzip suffix.</summary>
    /// <param name="file">Destination with deliberately mismatched or uppercase suffix.</param>
    /// <param name="compression">Explicit compression choice.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("data.csv.zst", "gzip")]
    [Arguments("data.CSV.GZ", "auto")]
    public async Task GzipOverrideAndUppercaseAutoRoundTrip(string file, string compression)
    {
        using var root = new TransferRoot();
        var database = root.Database;
        _ = await database.ExecuteSqlAsync("CREATE TABLE src (id INTEGER, label VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO src VALUES (1,'alpha')", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"COPY src TO '{file}' (FORMAT csv, HEADER true, COMPRESSION {compression})", CancellationToken.None);
        await using (var encoded = File.OpenRead(root.Combine(file)))
        await using (var gzip = new GZipStream(encoded, CompressionMode.Decompress))
        using (var reader = new StreamReader(gzip, Encoding.UTF8))
        {
            var text = await reader.ReadToEndAsync();
            await Assert.That(text.Replace("\r\n", "\n", StringComparison.Ordinal)).IsEqualTo(Csv);
        }

        var rows = await database.QueryFilesSqlAsync(
            $"SELECT label FROM read_csv('{file}', compression='{compression}')",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][LabelColumn]).IsEqualTo(Label);
        _ = await database.ExecuteSqlAsync("CREATE TABLE restored (id INTEGER, label VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"COPY restored FROM '{file}' (FORMAT csv, HEADER true, COMPRESSION {compression})", CancellationToken.None);
        var restored = await database.Current.QuerySql("SELECT label FROM restored", CancellationToken.None).SingleAsync();
        await Assert.That(restored[LabelColumn]).IsEqualTo(Label);
    }
}

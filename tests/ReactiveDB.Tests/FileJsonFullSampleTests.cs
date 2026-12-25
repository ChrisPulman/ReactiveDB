// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks extended and complete sampling of rooted JSON files.</summary>
public sealed class FileJsonFullSampleTests
{
    /// <summary>Records before the late ones, beyond the default sample.</summary>
    private const int PrefixRows = 200;

    /// <summary>Sample that reaches the last record.</summary>
    private const int ExtendedSample = 300;

    /// <summary>Late field name.</summary>
    private const string Late = "late";

    /// <summary>Numeric field name.</summary>
    private const string Number = "n";

    /// <summary>Late fractional value.</summary>
    private const decimal Fraction = 1.25M;

    /// <summary>An extended sample finds late fields, late decimals and late mixed values, and every enumeration replays all records.</summary>
    /// <param name="reader">JSON reader.</param>
    /// <param name="sampleSize">SQL sampling limit, or minus one for all records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_json", -1)]
    [Arguments("read_json_auto", ExtendedSample)]
    [Arguments("read_ndjson_auto", -1)]
    [Arguments("read_ndjson_auto", ExtendedSample)]
    public async Task LateFieldsAreFound(string reader, int sampleSize)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("late.json"), Input());
        var sql = $"SELECT n, late, mixed FROM {reader}('late.json', sample_size={sampleSize})";
        var query = root.Database.QueryFilesSqlAsync(sql, CancellationToken.None);
        for (var pass = 0; pass <= 1; pass++)
        {
            var rows = await query.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(PrefixRows + 1);
            await Assert.That(rows[0][Number]).IsEqualTo(1M);
            await Assert.That(rows[0][Late]).IsNull();
            await Assert.That(rows[^1][Number]).IsEqualTo(Fraction);
            await Assert.That(rows[^1][Late]).IsEqualTo("yes");
            await Assert.That(rows[^1]["mixed"]?.ToString()).IsEqualTo("two");
        }
    }

    /// <summary>The types of a complete sample are the ones of all records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypesFollowTheSample()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("types.json"), "[{\"n\":1,\"empty\":null,\"flag\":true},{\"n\":1.25,\"text\":\"a\",\"list\":[1]}]");
        const string sql = "DESCRIBE SELECT * FROM read_json_auto('types.json', sample_size=-1)";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(' ', Array.ConvertAll(rows, static row => row["column_type"]))).IsEqualTo("DECIMAL(28,2) JSON BOOLEAN VARCHAR JSON");
    }

    /// <summary>A sample that ends before the new field still reports it.</summary>
    /// <param name="option">Optional sampling argument.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(", sample_size=1")]
    [Arguments(", sample_size=200")]
    public async Task FieldsAfterTheSampleAreReported(string option)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("late.json"), Input());
        var sql = $"SELECT * FROM read_ndjson_auto('late.json'{option})";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
    }

    /// <summary>Files with different fields are combined by name after complete discovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesAreCombinedByName()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.json"), "{\"n\":1}\n");
        await File.WriteAllTextAsync(root.Combine("b.json"), "{\"n\":2}\n{\"n\":3,\"late\":\"yes\"}\n");
        const string sql = "SELECT n, late FROM read_ndjson_auto('*.json', union_by_name=true, sample_size=-1) ORDER BY n";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(' ', Array.ConvertAll(rows, static row => $"{row[Number]}{row[Late]}"))).IsEqualTo("1 2 3yes");
    }

    /// <summary>Creates records whose last one adds a field and changes the types of the others.</summary>
    /// <returns>One object in each line.</returns>
    private static string Input() =>
        $"{string.Concat(Enumerable.Repeat("{\"n\":1,\"mixed\":2}\n", PrefixRows))}{{\"n\":1.25,\"mixed\":\"two\",\"late\":\"yes\"}}\n";
}

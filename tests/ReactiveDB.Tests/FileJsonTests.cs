// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks JSON relation readers over granted files and globs.</summary>
public sealed class FileJsonTests
{
    /// <summary>Rows exceeding the schema sampling prefix.</summary>
    private const int SampleRows = 129;

    /// <summary>Expected fixture record count.</summary>
    private const int Two = 2;

    /// <summary>Discovery and full row enumeration accept independent live cancellation tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentDiscoveryAndConsumerTokensComplete()
    {
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await using var stream = new MemoryStream("[{\"id\":1},{\"id\":2}]"u8.ToArray());
        var data = await SqlFileJson.ReadAsync(stream, statement.Token);
        var rows = await data.Rows.ToArrayAsync(consumer.Token);
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(data.Names[0]).IsEqualTo("id");
        await Assert.That(rows[0][0]).IsEqualTo(1L);
        await Assert.That(rows[1][0]).IsEqualTo((long)Two);
        await Assert.That(statement.IsCancellationRequested).IsFalse();
        await Assert.That(consumer.IsCancellationRequested).IsFalse();
    }

    /// <summary>Array readers expose object fields and preserve explicit and missing nulls.</summary>
    /// <param name="reader">JSON array reader name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_json")]
    [Arguments("read_json_auto")]
    public async Task ArrayRecordsAndNulls(string reader)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("records.json"), "[{\"id\":1,\"name\":null},{\"id\":2}]");
        var rows = await root.Database.QueryFilesSqlAsync($"SELECT id, name FROM {reader}('records.json') ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(Convert.ToInt64(rows[0]["id"])).IsEqualTo(1L);
        await Assert.That(Convert.ToInt64(rows[1]["id"])).IsEqualTo((long)Two);
        await Assert.That(rows[0]["name"]).IsNull();
        await Assert.That(rows[1]["name"]).IsNull();
    }

    /// <summary>Newline readers combine matching files before relational filtering and ordering.</summary>
    /// <param name="reader">Newline JSON reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_ndjson")]
    [Arguments("read_ndjson_auto")]
    public async Task NewlineGlobReadsAllFiles(string reader)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("part-a.ndjson"), "{\"id\":2,\"label\":\"second\"}\n");
        await File.WriteAllTextAsync(root.Combine("part-b.ndjson"), "{\"id\":1,\"label\":\"first\"}\n");
        var rows = await root.Database.QueryFilesSqlAsync($"SELECT label FROM {reader}('part-*.ndjson') ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["label"]).IsEqualTo("first");
        await Assert.That(rows[1]["label"]).IsEqualTo("second");
    }

    /// <summary>JSON array globs expose records from every matched container.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArrayGlob()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.json"), "[{\"id\":1}]");
        await File.WriteAllTextAsync(root.Combine("b.json"), "[{\"id\":2}]");
        var rows = await root.Database.QueryFilesSqlAsync("SELECT id FROM read_json_auto('*.json') ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(Convert.ToInt64(rows[0]["id"])).IsEqualTo(1L);
        await Assert.That(Convert.ToInt64(rows[1]["id"])).IsEqualTo((long)Two);
    }

    /// <summary>Out-of-range JSON numbers retain their exact token without numeric truncation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericOverflowRetainsJsonToken()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("overflow.json"), "[{\"value\":1e999}]");
        var row = await root.Database.QueryFilesSqlAsync("SELECT value FROM read_json_auto('overflow.json')", CancellationToken.None).SingleAsync();
        await Assert.That(((System.Text.Json.JsonElement)row["value"]!).GetRawText()).IsEqualTo("1e999");
    }

    /// <summary>Null-only sampled columns and missing fields after the sampling prefix remain SQL null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullOnlySampleAndLateMissingFields()
    {
        using var root = new TransferRoot();
        var sampled = string.Concat(Enumerable.Repeat("{\"value\":null}\n", SampleRows));
        await File.WriteAllTextAsync(root.Combine("sample.ndjson"), $"{sampled}{{}}\n");
        var rows = await root.Database.QueryFilesSqlAsync("SELECT value FROM read_ndjson_auto('sample.ndjson')", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SampleRows + 1);
        foreach (var row in rows)
        {
            await Assert.That(row["value"]).IsNull();
        }
    }

    /// <summary>Malformed records fail during enumeration instead of silently disappearing.</summary>
    /// <param name="reader">Reader.</param>
    /// <param name="payload">Malformed input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_json", "[{\"id\":]")]
    [Arguments("read_json_auto", "[{\"id\":]")]
    [Arguments("read_ndjson", "{\"id\":}\n")]
    [Arguments("read_ndjson_auto", "{\"id\":}\n")]
    [Arguments("read_ndjson", "[{\"id\":1}]\n")]
    public async Task MalformedRecordsAreRejected(string reader, string payload)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("invalid.json"), payload);
        var sql = $"SELECT * FROM {reader}('invalid.json')";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<System.Text.Json.JsonException>();
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks configurable JSON parser bounds and structural inference.</summary>
public sealed class JsonStructureOptionsTests
{
    /// <summary>Last duplicate value.</summary>
    private const long Last = 2;

    /// <summary>Higher depth limits reach both discovery and replay and retain raw nested values.</summary>
    /// <param name="sample">Sampling policy.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(-1)]
    public async Task ConfiguredDepth(int sample)
    {
        using var root = new TransferRoot();
        const int nesting = 70;
        var text = $"{{\"nested\":{new string('[', nesting)}0{new string(']', nesting)}}}";
        await File.WriteAllTextAsync(root.Combine("depth.json"), text);
        var sql = $"SELECT nested FROM read_json('depth.json', maximum_depth=80, sample_size={sample})";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(((JsonElement)rows[0]["nested"]!).ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT * FROM read_json('depth.json')", CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
    }

    /// <summary>Raw JSON readers enforce parsing, depth and object size bounds.</summary>
    /// <param name="reader">Raw reader name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("read_json_objects")]
    [Arguments("read_ndjson_objects")]
    public async Task RawValuesAreValidated(string reader)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("raw.json"), "{\"x\":{}}");
        var sql = $"SELECT * FROM {reader}('raw.json', maximum_depth=1)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
        sql = $"SELECT * FROM {reader}('raw.json', maximum_depth=2, maximum_object_size=8)";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        sql = $"SELECT * FROM {reader}('raw.json', maximum_object_size=7)";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
        await File.WriteAllTextAsync(root.Combine("raw.json"), "{\"x\":}");
        sql = $"SELECT * FROM {reader}('raw.json')";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
    }

    /// <summary>Reader-specific controls are checked before opening the file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsJsonSettingsOnCsv()
    {
        using var files = await PartitionedFiles.CreateAsync();
        await Assert.That(() => files.QueryAsync("SELECT * FROM read_csv('missing.csv', maximum_depth=1)")).Throws<FormatException>();
    }

    /// <summary>Invalid depth and structural thresholds fail during binding.</summary>
    /// <param name="option">Invalid option.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("maximum_depth=0")]
    [Arguments("maximum_depth=257")]
    [Arguments("maximum_object_size=0")]
    [Arguments("map_inference_threshold=-2")]
    [Arguments("field_appearance_threshold=-0.1")]
    [Arguments("field_appearance_threshold=1.1")]
    [Arguments("field_appearance_threshold=NaN")]
    public async Task InvalidOptions(string option) =>
        await Assert.That(() => SqlFileOptions.Parse($"'input.json', {option}")).Throws<FormatException>();

    /// <summary>Distinct field and sparse appearance rules infer exact JSON-valued maps.</summary>
    /// <param name="options">Map inference configuration.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("map_inference_threshold=1")]
    [Arguments("map_inference_threshold=-1, field_appearance_threshold=0.75")]
    public async Task InfersMaps(string options)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("maps.json"), "[{\"m\":{\"a\":1}},{\"m\":{\"b\":null}}]");
        var rows = await root.Database.QueryFilesSqlAsync($"SELECT m FROM read_json('maps.json', {options})", CancellationToken.None).ToArrayAsync();
        var first = (SqlMap)rows[0]["m"]!;
        var second = (SqlMap)rows[1]["m"]!;
        await Assert.That(first[0].Key).IsEqualTo("a");
        await Assert.That(((JsonElement)first[0].Value!).GetInt64()).IsEqualTo(1L);
        await Assert.That(second[0].Value).IsNull();
    }

    /// <summary>Structural inference preserves defaults, handles duplicates and freezes its sampled shape.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FrozenStructure()
    {
        var column = new JsonAutoColumn("m", 0);
        var row = JsonRecord.Parse("{\"m\":{\"a\":1,\"a\":2}}");
        column.Observe(row["m"]);
        await Assert.That(column.Declaration()).IsEqualTo("MAP(VARCHAR, JSON)");
        var map = (SqlMap)column.Read(row)!;
        await Assert.That(map.Count).IsEqualTo(1);
        await Assert.That(((JsonElement)map[0].Value!).GetInt64()).IsEqualTo(Last);
        await Assert.That(() => column.Read(JsonRecord.Parse("{\"m\":1}"))).Throws<JsonException>();
        column.Observe(1L);
        await Assert.That(column.Declaration()).IsEqualTo("JSON");
        var sparse = new JsonAutoColumn("m", int.MaxValue, 1);
        sparse.Observe(JsonRecord.Parse("{\"m\":{}} ")["m"]);
        sparse.Observe(null);
        await Assert.That(sparse.Declaration()).IsEqualTo("JSON");
        var disabled = new JsonAutoColumn("m");
        disabled.Observe(row["m"]);
        await Assert.That(disabled.Declaration()).IsEqualTo("JSON");
        await Assert.That(disabled.Read(row) is JsonElement).IsTrue();
    }
}

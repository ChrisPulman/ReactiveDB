// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks durable JSON COPY of nested structs and arrays.</summary>
public sealed class CopyNestedPersistenceTests
{
    /// <summary>Nested source and destination column declarations.</summary>
    private const string Columns = "id INTEGER PRIMARY KEY, details STRUCT(name VARCHAR, stats STRUCT(code INTEGER, flags BOOLEAN[]), samples INTEGER[]), matrix BIGINT[][]";

    /// <summary>Expected number of transferred records.</summary>
    private const long RecordCount = 3;

    /// <summary>First nested code.</summary>
    private const int Code = 7;

    /// <summary>First nested integer from the last sample.</summary>
    private const int Sample = 3;

    /// <summary>First row matrix values.</summary>
    private const long FirstMatrix = 11;

    /// <summary>Second row in the first matrix.</summary>
    private const long SecondMatrix = 12;

    /// <summary>Second array index.</summary>
    private const int Second = 2;

    /// <summary>Exports and imports nested JSON, then recovers independently of the original file.</summary>
    /// <param name="array">Whether the JSON export uses a top-level array.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripSurvivesJournalAndCheckpoint(bool array)
    {
        using var root = new TransferRoot();
        var path = root.Combine("nested-copy.dbrx");
        var file = array ? "nested.json" : "nested.jsonl";
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            database.FileTransferRoot = root.Path;
            _ = await database.ExecuteSqlAsync($"CREATE TABLE source ({Columns})", token);
            _ = await database.ExecuteSqlAsync($"CREATE TABLE imported ({Columns})", token);
            _ = await database.ExecuteSqlAsync(
                "INSERT INTO source VALUES "
                + "(1, struct_pack(name := 'alpha', stats := struct_pack(code := 7, flags := [true,NULL,false]), samples := [1,NULL,3]), [[11,NULL],[12]]), "
                + "(2, struct_pack(name := NULL, stats := NULL, samples := []), NULL), (3, NULL, [[],[0]])",
                token);
            var version = database.Current.Version;
            var mode = array ? "(FORMAT json, ARRAY true)" : "(FORMAT json)";
            await Assert.That(await database.ExecuteSqlAsync($"COPY (SELECT * FROM source ORDER BY id) TO '{file}' {mode}", token)).IsEqualTo(RecordCount);
            await Assert.That(database.Current.Version).IsEqualTo(version);
            await AssertJsonShapeAsync(root.Combine(file), array);
            await database.CheckpointAsync(token);
            await Assert.That(await database.ExecuteSqlAsync($"COPY imported FROM '{file}' (FORMAT json)", token)).IsEqualTo(RecordCount);
            await VerifyAsync(database);
        }

        File.Delete(root.Combine(file));
        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored);
    }

    /// <summary>Checks that JSON represents nested data as objects and arrays.</summary>
    /// <param name="path">Exported JSON path.</param>
    /// <param name="array">Whether the export is a top-level array.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertJsonShapeAsync(string path, bool array)
    {
        var text = await File.ReadAllTextAsync(path);
        var first = array ? text : text.Split('\n', StringSplitOptions.RemoveEmptyEntries)[0];
        using var json = JsonDocument.Parse(first);
        var row = array ? json.RootElement[0] : json.RootElement;
        var details = row.GetProperty("details");
        await Assert.That(details.ValueKind).IsEqualTo(JsonValueKind.Object);
        await Assert.That(details.GetProperty("stats").ValueKind).IsEqualTo(JsonValueKind.Object);
        await Assert.That(details.GetProperty("samples").ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert.That(row.GetProperty("matrix").ValueKind).IsEqualTo(JsonValueKind.Array);
    }

    /// <summary>Checks nested values, empty arrays and nulls through SQL after recovery.</summary>
    /// <param name="database">Durable database.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        const string missing = "missing";
        const string sampleCount = "sample_count";
        const string firstMatrix = "first_matrix";
        const string sql = "SELECT id, details IS NULL AS missing, struct_extract(details,'name') AS name, "
            + "struct_extract(struct_extract(details,'stats'),'code') AS code, "
            + "struct_extract(struct_extract(details,'stats'),'flags')[1] AS first_flag, "
            + "struct_extract(struct_extract(details,'stats'),'flags')[2] AS null_flag, "
            + "struct_extract(struct_extract(details,'stats'),'flags')[3] AS last_flag, "
            + "len(struct_extract(details,'samples')) AS sample_count, struct_extract(details,'samples')[3] AS sample, "
            + "matrix[1][1] AS first_matrix, matrix[2][1] AS second_matrix FROM imported ORDER BY id";
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo((int)RecordCount);
        await Assert.That((bool)rows[0][missing]!).IsFalse();
        await Assert.That(rows[0]["name"]).IsEqualTo("alpha");
        await Assert.That(rows[0]["code"]).IsEqualTo(Code);
        await Assert.That((bool)rows[0]["first_flag"]!).IsTrue();
        await Assert.That(rows[0]["null_flag"]).IsNull();
        await Assert.That((bool)rows[0]["last_flag"]!).IsFalse();
        await Assert.That(rows[0][sampleCount]).IsEqualTo(RecordCount);
        await Assert.That(rows[0]["sample"]).IsEqualTo(Sample);
        await Assert.That(rows[0][firstMatrix]).IsEqualTo(FirstMatrix);
        await Assert.That(rows[0]["second_matrix"]).IsEqualTo(SecondMatrix);
        await Assert.That((bool)rows[1][missing]!).IsFalse();
        await Assert.That(rows[1]["name"]).IsNull();
        await Assert.That(rows[1]["code"]).IsNull();
        await Assert.That(rows[1][sampleCount]).IsEqualTo(0L);
        await Assert.That(rows[1][firstMatrix]).IsNull();
        await Assert.That((bool)rows[Second][missing]!).IsTrue();
        await Assert.That(rows[Second][sampleCount]).IsNull();
        await Assert.That(rows[Second][firstMatrix]).IsNull();
        await Assert.That(rows[Second]["second_matrix"]).IsEqualTo(0L);
    }
}

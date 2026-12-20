// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies format selection for SQL COPY source lists.</summary>
public sealed class SqlCopyListFormatTests
{
    /// <summary>Create Table fixture.</summary>
    private const string CreateTable = "CREATE TABLE t (id INTEGER)";

    /// <summary>Different inferred formats and unknown extensions fail without inserting rows.</summary>
    /// <param name="paths">Source list.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("'a.csv', 'b.json'")]
    [Arguments("'b.json', 'a.csv'")]
    [Arguments("'a.csv', 'c.parquet'")]
    [Arguments("'a.csv', 'unknown.data'")]
    [Arguments("'unknown.data', 'a.csv'")]
    public async Task RejectsMixedOrUnknownInferredFormats(string paths)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync(CreateTable);
        _ = await root.ExecuteAsync("INSERT INTO t VALUES (9)");
        _ = await root.ExecuteAsync("COPY (SELECT 1 AS id) TO 'a.csv'");
        _ = await root.ExecuteAsync("COPY (SELECT 2 AS id) TO 'b.json'");
        _ = await root.ExecuteAsync("COPY (SELECT 3 AS id) TO 'c.parquet'");
        await File.WriteAllTextAsync(root.Combine("unknown.data"), "id\n4\n");
        var version = root.Database.Current.Version;

        await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM [{paths}]")).Throws<FormatException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id FROM t"))
            .IsEquivalentTo(["id=Int32:9;"]);
    }

    /// <summary>An explicit format selects the reader for every file regardless of its extension.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExplicitFormatOverridesAllExtensions()
    {
        const long expectedRows = 3;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.json"), "id\n1\n");
        await File.WriteAllTextAsync(root.Combine("b.parquet"), "id\n2\n");
        await File.WriteAllTextAsync(root.Combine("c.data"), "id\n3\n");
        _ = await root.ExecuteAsync(CreateTable);

        await Assert.That(await root.ExecuteAsync("COPY t FROM ['a.json', 'b.parquet', 'c.data'] (FORMAT csv)")).IsEqualTo(expectedRows);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id FROM t ORDER BY id"))
            .IsEquivalentTo(["id=Int32:1;", "id=Int32:2;", "id=Int32:3;"]);
    }

    /// <summary>Equivalent JSON extensions and case variants infer the same format.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InfersEquivalentJsonExtensions()
    {
        const long expectedRows = 3;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.JSON"), "{\"id\":1}\n");
        await File.WriteAllTextAsync(root.Combine("b.jsonl"), "{\"id\":2}\n");
        await File.WriteAllTextAsync(root.Combine("c.ndjson"), "{\"id\":3}\n");
        _ = await root.ExecuteAsync(CreateTable);

        await Assert.That(await root.ExecuteAsync("COPY t FROM ['a.JSON', 'b.jsonl', 'c.ndjson']")).IsEqualTo(expectedRows);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id FROM t ORDER BY id"))
            .IsEquivalentTo(["id=Int32:1;", "id=Int32:2;", "id=Int32:3;"]);
    }

    /// <summary>Invalid option values are rejected for source lists before rows are inserted.</summary>
    /// <param name="options">Option list.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("FORMAT xml")]
    [Arguments("HEADER maybe")]
    [Arguments("DELIMITER ';;'")]
    [Arguments("FORMAT json, HEADER true")]
    [Arguments("FORMAT csv, FORMAT json")]
    public async Task RejectsInvalidOptions(string options)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("a.csv"), "id\n1\n");
        await File.WriteAllTextAsync(root.Combine("b.csv"), "id\n2\n");
        _ = await root.ExecuteAsync(CreateTable);
        var version = root.Database.Current.Version;

        await Assert.That(async () => await root.ExecuteAsync($"COPY t FROM ['a.csv', 'b.csv'] ({options})")).Throws<FormatException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT id FROM t")).IsEmpty();
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies named declarations and enum labels survive logical file transfer.</summary>
public sealed class SqlNamedTypeTransferTests
{
    /// <summary>Input rows.</summary>
    private const long SourceCount = 3;

    /// <summary>Rows from both tables.</summary>
    private const long ExportCount = SourceCount * 2;

    /// <summary>Nested rows.</summary>
    private const long NestedCount = 2;

    /// <summary>Original data query.</summary>
    private const string RowsQuery = "SELECT * FROM values_data ORDER BY id";

    /// <summary>DDL-13: exports dependencies before aliases and preserves empty and nullable declarations.</summary>
    /// <param name="format">File codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("csv")]
    [Arguments("json")]
    [Arguments("parquet")]
    public async Task RoundTripsNamedScalars(string format)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TYPE z_status AS ENUM ('ready', 'wait')");
        _ = await root.ExecuteAsync("CREATE TYPE a_status AS z_status");
        _ = await root.ExecuteAsync("CREATE TYPE counter AS BIGINT");
        _ = await root.ExecuteAsync("CREATE TABLE values_data (id INTEGER, state a_status, amount counter)");
        _ = await root.ExecuteAsync("CREATE TABLE empty_data (state z_status, amount counter)");
        _ = await root.ExecuteAsync("INSERT INTO values_data VALUES (1, 'wait', 9007199254740993), (2, 'ready', NULL), (3, NULL, NULL)");
        await Assert.That(await root.ExecuteAsync($"COPY values_data TO 'values.{format}'")).IsEqualTo(SourceCount);
        _ = await root.ExecuteAsync("CREATE TABLE copied (id INTEGER, state a_status, amount counter)");
        await Assert.That(await root.ExecuteAsync($"COPY copied FROM 'values.{format}'")).IsEqualTo(SourceCount);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM copied ORDER BY id"))
            .IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, RowsQuery));
        await Assert.That(await root.ExecuteAsync($"EXPORT DATABASE 'out' (FORMAT {format})")).IsEqualTo(ExportCount);
        var schema = await File.ReadAllTextAsync(root.Combine("out/schema.sql"));
        await Assert.That(schema.IndexOf("CREATE TYPE z_status", StringComparison.Ordinal) < schema.IndexOf("CREATE TYPE a_status", StringComparison.Ordinal)).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(root.Combine("out/manifest.json"))).Contains("\"version\": 2");
        var restored = root.Create();
        await Assert.That(await restored.ExecuteSqlAsync("IMPORT DATABASE 'out'", CancellationToken.None)).IsEqualTo(ExportCount);
        await Assert.That(await TransferRoot.RowsAsync(restored.Current, RowsQuery))
            .IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, RowsQuery));
        await Assert.That(await TransferRoot.RowsAsync(restored.Current, "DESCRIBE empty_data"))
            .IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, "DESCRIBE empty_data"));
        await Assert.That(async () => await restored.ExecuteSqlAsync("INSERT INTO values_data VALUES (4, 'missing', 1)", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>DDL-13: nested structural aliases preserve their declared names through JSON and Parquet.</summary>
    /// <param name="format">Nested file codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json")]
    [Arguments("parquet")]
    public async Task RoundTripsStructuralAliases(string format)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TYPE numbers AS INTEGER[]");
        _ = await root.ExecuteAsync("CREATE TYPE payload AS STRUCT(label VARCHAR, values numbers)");
        _ = await root.ExecuteAsync("CREATE TABLE nested_data (id INTEGER, data payload)");
        _ = await root.ExecuteAsync("INSERT INTO nested_data VALUES (1, {'label':'hello','values':[3,NULL]}), (2, NULL)");
        _ = await root.ExecuteAsync($"EXPORT DATABASE 'out' (FORMAT {format})");
        var restored = root.Create();
        await Assert.That(await restored.ExecuteSqlAsync("IMPORT DATABASE 'out'", CancellationToken.None)).IsEqualTo(NestedCount);
        const string query = "SELECT id, data.label AS label, data.values[1] AS first FROM nested_data ORDER BY id";
        await Assert.That(await TransferRoot.RowsAsync(restored.Current, query)).IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, query));
        await Assert.That(async () => await restored.ExecuteSqlAsync("INSERT INTO nested_data VALUES (3, {'label':'bad','values':['bad']})", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>An invalid imported declaration rolls back preceding named declarations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidImportRollsBackTypes()
    {
        using var root = new TransferRoot();
        _ = Directory.CreateDirectory(root.Combine("bad"));
        await File.WriteAllTextAsync(
            root.Combine("bad/manifest.json"),
            """{"format":"ReactiveDB export","version":2,"data":"csv","schema":["CREATE TYPE first_type AS BIGINT","CREATE TYPE second_type AS missing_type"],"tables":[],"sequences":[]}""");
        await Assert.That(async () => await root.ExecuteAsync("IMPORT DATABASE 'bad'")).Throws<FormatException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(0L);
        _ = await root.ExecuteAsync("CREATE TYPE first_type AS INTEGER");
        _ = await root.ExecuteAsync("CREATE TABLE usable (v first_type)");
        await Assert.That(await root.ExecuteAsync("INSERT INTO usable VALUES (1)")).IsEqualTo(1L);
    }
}

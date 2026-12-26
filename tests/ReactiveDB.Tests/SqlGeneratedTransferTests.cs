// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies that logical transfers recompute generated columns.</summary>
public sealed class SqlGeneratedTransferTests
{
    /// <summary>COPY reads ordinary columns and exports generated values as query results.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CopiesOrdinaryInputsAndGeneratedOutputs()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER, doubled INTEGER GENERATED ALWAYS AS (id * 2))");
        await File.WriteAllTextAsync(root.Combine("input.csv"), "id\n3\n");
        await Assert.That(await root.ExecuteAsync("COPY t FROM 'input.csv'")).IsEqualTo(1L);
        _ = await root.ExecuteAsync("COPY t TO 'output.csv'");
        await Assert.That(await File.ReadAllTextAsync(root.Combine("output.csv"))).IsEqualTo("id,doubled\n3,6\n");
        await Assert.That(async () => await root.ExecuteAsync("COPY t (doubled) FROM 'input.csv'")).Throws<FormatException>();
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM t"))
            .IsEquivalentTo(["id=Int32:3;doubled=Int32:6;"]);
    }

    /// <summary>Database exports preserve expressions and load only ordinary values.</summary>
    /// <param name="format">Data encoding.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("csv")]
    [Arguments("json")]
    [Arguments("parquet")]
    public async Task ExportsAndImportsGeneratedDefinitions(string format)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (id INTEGER, doubled INTEGER GENERATED ALWAYS AS (id * 2))");
        _ = await root.ExecuteAsync("INSERT INTO t (id) VALUES (3)");
        await Assert.That(await root.ExecuteAsync($"EXPORT DATABASE 'saved' (FORMAT {format})")).IsEqualTo(1L);
        var copy = root.Create();
        await Assert.That(await copy.ExecuteSqlAsync("IMPORT DATABASE 'saved'", CancellationToken.None)).IsEqualTo(1L);
        await Assert.That(await TransferRoot.RowsAsync(copy.Current, "SELECT * FROM t"))
            .IsEquivalentTo(["id=Int32:3;doubled=Int32:6;"]);
        await Assert.That(async () => await copy.ExecuteSqlAsync("IMPORT DATABASE 'saved'", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Generated-only transfer failures leave the source and destination unchanged.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsGeneratedOnlyInputAndDatabaseExport()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE t (answer INTEGER GENERATED ALWAYS AS (42))");
        await File.WriteAllTextAsync(root.Combine("input.csv"), "answer\n42\n");
        await Assert.That(async () => await root.ExecuteAsync("COPY t FROM 'input.csv'")).Throws<NotSupportedException>();
        await Assert.That(async () => await root.ExecuteAsync("EXPORT DATABASE 'saved'")).Throws<NotSupportedException>();
        await Assert.That(Directory.Exists(root.Combine("saved"))).IsFalse();
        await Assert.That(await root.ExecuteAsync("COPY t TO 'empty.csv'")).IsEqualTo(0L);
        await Assert.That(await File.ReadAllTextAsync(root.Combine("empty.csv"))).IsEqualTo("answer\n");
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies multi-file Parquet COPY imports through a granted transfer root.</summary>
public sealed class SqlCopyListParquetTests
{
    /// <summary>Imports typed nullable values from each file, including repeated list entries.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ImportsTypedNullableColumnsFromMultipleFiles()
    {
        const long expectedRows = 4;
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, amount DOUBLE, label VARCHAR, flag BOOLEAN, day DATE)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1, 1.5, 'first', true, DATE '2024-02-29'), (2, NULL, NULL, NULL, NULL), (3, -2.5, 'third', false, DATE '2023-01-01')");
        _ = await root.ExecuteAsync("COPY (SELECT * FROM src WHERE id < 3) TO 'first.parquet'");
        _ = await root.ExecuteAsync("COPY (SELECT * FROM src WHERE id = 3) TO 'second.parquet'");
        _ = await root.ExecuteAsync("CREATE TABLE dst (id INTEGER, amount DOUBLE, label VARCHAR, flag BOOLEAN, day DATE)");

        await Assert.That(await root.ExecuteAsync("COPY dst FROM ['second.parquet', 'first.parquet', 'second.parquet']")).IsEqualTo(expectedRows);
        var source = await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM src ORDER BY id");
        var repeated = await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM src WHERE id = 3");
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM dst ORDER BY id"))
            .IsEquivalentTo([.. source, .. repeated]);
    }

    /// <summary>Rolls back rows from earlier files when a later file has an incompatible value.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RollsBackWhenLaterFileHasIncompatibleColumn()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, label VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (2, 'new')");
        _ = await root.ExecuteAsync("COPY src TO 'good.parquet'");
        _ = await root.ExecuteAsync("COPY (SELECT 'invalid' AS id, 'bad' AS label) TO 'bad.parquet'");
        _ = await root.ExecuteAsync("CREATE TABLE dst (id INTEGER, label VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO dst VALUES (1, 'kept')");
        var version = root.Database.Current.Version;

        await Assert.That(async () => await root.ExecuteAsync("COPY dst FROM ['good.parquet', 'bad.parquet']")).Throws<FormatException>();
        await Assert.That(root.Database.Current.Version).IsEqualTo(version);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM dst"))
            .IsEquivalentTo(["id=Int32:1;label=String:kept;"]);
    }
}

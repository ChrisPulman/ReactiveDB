// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks the OPS acceptance criteria for discovery, storage inspection, import and backup.</summary>
public sealed class SqlOperationCriteriaTests
{
    /// <summary>Table used by the discovery criteria.</summary>
    private const string Stock = "CREATE TABLE stock (id INT PRIMARY KEY, qty INT DEFAULT 3)";

    /// <summary>OPS-01 describes both columns in order, and types a projection without reading its rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DescribeDoesNotScan()
    {
        const string failing = "SELECT CAST(CASE WHEN id = 1 THEN 'bad' ELSE '1' END AS INTEGER) + 1 AS next_id FROM stock";
        var database = new Database();
        await SetupAsync(database, $"{Stock}; INSERT INTO stock VALUES (1,2)");
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "DESCRIBE stock"))
            .IsEqualTo("id|INTEGER|NO|PRI|NULL|NULL;qty|INTEGER|YES|NULL|3|NULL");
        await Assert.That(await ReadAsync(database.Current, "DESCRIBE SELECT id + 1 AS next_id FROM stock")).IsEqualTo("next_id");
        await Assert.That(await ReadAsync(database.Current, $"DESCRIBE {failing}")).IsEqualTo("next_id");
        await Assert.That(async () => await SqlCriterionRows.ReadAsync(database.Current, failing)).Throws<FormatException>();
    }

    /// <summary>OPS-02 keeps a table created by another transaction out of an older snapshot.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ShowTablesUsesSnapshot()
    {
        const string show = "SHOW ALL TABLES";
        var database = new Database();
        var before = database.Current;
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE fresh (a INTEGER, b VARCHAR)", token);
            },
            CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(before, show)).IsEmpty();
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, show)).IsEqualTo("reactivedb|main|fresh|[a,b]|[INTEGER,VARCHAR]|False");
    }

    /// <summary>OPS-04 reports the same declared default through both discovery forms.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ColumnDefaultsMatchDescribe()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE t (a INTEGER DEFAULT 3, b VARCHAR DEFAULT 'x', c INTEGER)");
        var described = await database.Current.QuerySql("DESCRIBE t", CancellationToken.None).ToArrayAsync();
        var columns = await database.Current.QuerySql(
            "SELECT column_name, column_default, ordinal_position FROM information_schema.columns WHERE table_name = 't' ORDER BY ordinal_position",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(columns.Length).IsEqualTo(described.Length);
        for (var index = 0; index < columns.Length; index++)
        {
            await Assert.That(columns[index]["ordinal_position"]).IsEqualTo(index + 1);
            await Assert.That(columns[index]["column_name"]).IsEqualTo(described[index]["column_name"]);
            await Assert.That(columns[index]["column_default"]).IsEqualTo(described[index]["default"]);
        }

        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT column_name FROM information_schema.columns WHERE table_name = 'absent'")).IsEmpty();
    }

    /// <summary>OPS-06 returns equal rows from both forms and never executes text inside a quoted name.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TableInfoFormsMatch()
    {
        var database = new Database();
        await SetupAsync(database, Stock);
        var before = database.Current;
        var pragma = await SqlCriterionRows.ReadAsync(before, "PRAGMA table_info('stock')");
        await Assert.That(pragma).IsEqualTo("0|id|INTEGER|True|NULL|True;1|qty|INTEGER|False|3|False");
        await Assert.That(await SqlCriterionRows.ReadAsync(before, "SELECT * FROM pragma_table_info('stock')")).IsEqualTo(pragma);
        foreach (var form in new[] { "PRAGMA table_info('x''; DROP TABLE stock; --')", "SELECT * FROM pragma_table_info('x''; DROP TABLE stock; --')" })
        {
            await Assert.That(async () => await SqlCriterionRows.ReadAsync(before, form)).Throws<KeyNotFoundException>();
        }

        await Assert.That(database.Current).IsSameReferenceAs(before);
    }

    /// <summary>OPS-07 inspects a checkpoint without inventing physical locations.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CheckpointStorageIsInspectable() => WithPathAsync(static async path =>
    {
        await using var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        _ = await file.ExecuteBatchAsync($"{Stock}; INSERT INTO stock (id) VALUES (1),(2)", CancellationToken.None);
        await file.CheckpointAsync(CancellationToken.None);
        var size = await file.Current.QuerySql("PRAGMA database_size", CancellationToken.None).SingleAsync();
        await Assert.That((long)size["block_size"]!).IsGreaterThan(0L);
        await Assert.That((long)size["used_blocks"]!).IsGreaterThan(0L);
        await Assert.That((long)size["free_blocks"]!).IsGreaterThanOrEqualTo(0L);
        const int columns = 2;
        const long rows = 2L;
        var segments = await file.Current.QuerySql("PRAGMA storage_info('stock')", CancellationToken.None).ToArrayAsync();
        await Assert.That(segments.Length).IsEqualTo(columns);
        foreach (var segment in segments)
        {
            await Assert.That(segment["start"]).IsEqualTo(0L);
            await Assert.That(segment["count"]).IsEqualTo(rows);
            await Assert.That((bool)segment["persistent"]!).IsFalse();
            await Assert.That(segment["block_id"]).IsNull();
        }

        await Assert.That(async () => await SqlCriterionRows.ReadAsync(file.Current, "PRAGMA storage_info('absent')")).Throws<KeyNotFoundException>();
    });

    /// <summary>OPS-09 preserves quoted newlines and doubled quotes, and imports nothing after a violation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ImportPreservesQuotedFields()
    {
        const string field = "3,\"line\nsays \"\"hi\"\"\"\n";
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE csv (id INTEGER PRIMARY KEY, v VARCHAR)");
        await File.WriteAllTextAsync(root.Combine("bad.csv"), $"id,v\n{field}3,duplicate\n", CancellationToken.None);
        await File.WriteAllTextAsync(root.Combine("good.csv"), $"id,v\n{field}4,plain\n", CancellationToken.None);
        await Assert.That(async () => await root.ExecuteAsync("COPY csv FROM 'bad.csv' (FORMAT CSV, HEADER true)")).Throws<InvalidOperationException>();
        await Assert.That(await SqlCriterionRows.ReadAsync(root.Database.Current, "SELECT count(*) FROM csv")).IsEqualTo("0");
        _ = await root.ExecuteAsync("COPY csv FROM 'good.csv' (FORMAT CSV, HEADER true)");
        await Assert.That(await SqlCriterionRows.ReadAsync(root.Database.Current, "SELECT id, v FROM csv ORDER BY id")).IsEqualTo("3|line\nsays \"hi\";4|plain");
    }

    /// <summary>OPS-11 restores only captured rows and rejects a changed payload byte before publication.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RestoreUsesCapturedRows() => WithPathAsync(static async path =>
    {
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE t (id INTEGER); INSERT INTO t VALUES (1)");
        var captured = database.Current;
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (2)", CancellationToken.None);
        await using var backup = new MemoryStream();
        await DatabaseBackup.WriteToStreamAsync(captured, backup, new(), CancellationToken.None);
        var damaged = backup.ToArray();
        damaged[damaged.Length >> 1] ^= 1;
        await using (var source = new MemoryStream(damaged))
        {
            await Assert.That(async () => await DatabaseRestore.RestoreAsync(source, path, new(), CancellationToken.None)).Throws<InvalidDataException>();
        }

        await Assert.That(File.Exists(path)).IsFalse();
        backup.Position = 0;
        await DatabaseRestore.RestoreAsync(backup, path, new(), CancellationToken.None);
        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(restored.Current, "SELECT id FROM t")).IsEqualTo("1");
    });
}

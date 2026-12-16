// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL mutations against database transactions.</summary>
public sealed class SqlMutationTests
{
    /// <summary>Mapped value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Second row key.</summary>
    private const int Two = 2;

    /// <summary>Third row key.</summary>
    private const int Three = 3;

    /// <summary>First row value.</summary>
    private const int Ten = 10;

    /// <summary>Second row value.</summary>
    private const int Twenty = 20;

    /// <summary>Third row value.</summary>
    private const int Thirty = 30;

    /// <summary>Source definition.</summary>
    private static readonly TableDefinition<int, (int Id, int Value)> Source = Define("source");

    /// <summary>Destination definition.</summary>
    private static readonly TableDefinition<int, (int Id, int Value)> Target = Define("target");

    /// <summary>Inserts rows by position and by reordered column names.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InsertValuesAndReorderedColumns()
    {
        var database = await CreateAsync();
        var inserted = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, 10), (2, 20)", CancellationToken.None);
        var reordered = await database.ExecuteSqlAsync("INSERT INTO source (value, id) VALUES (30, 3)", CancellationToken.None);
        var rows = database.Current.Open(Source).Current.Rows;
        await Assert.That(inserted).IsEqualTo((long)Two);
        await Assert.That(reordered).IsEqualTo(1L);
        await Assert.That(rows.Count).IsEqualTo(Three);
        await Assert.That(rows[1]).IsEqualTo((1, Ten));
        await Assert.That(rows[Two]).IsEqualTo((Two, Twenty));
        await Assert.That(rows[Three]).IsEqualTo((Three, Thirty));
    }

    /// <summary>Copies selected rows into another mapped table.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InsertSelect()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, 10), (2, 20)", CancellationToken.None);
        var affected = await database.ExecuteSqlAsync("INSERT INTO target (id, value) SELECT id, value FROM source WHERE id = 2", CancellationToken.None);
        var rows = database.Current.Open(Target).Current.Rows;
        await Assert.That(affected).IsEqualTo(1L);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[Two]).IsEqualTo((Two, Twenty));
    }

    /// <summary>Evaluates assignments against old values while swapping keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UpdateSwapsColumnsAndKeys()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO target VALUES (1, 10)", CancellationToken.None);
        var single = await database.ExecuteSqlAsync("UPDATE target SET id = value, value = id", CancellationToken.None);
        await Assert.That(single).IsEqualTo(1L);
        await Assert.That(database.Current.Open(Target).Current.Rows[Ten]).IsEqualTo((Ten, 1));
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, 2), (2, 1)", CancellationToken.None);
        var affected = await database.ExecuteSqlAsync("UPDATE source SET id = value, value = 10", CancellationToken.None);
        var rows = database.Current.Open(Source).Current.Rows;
        await Assert.That(affected).IsEqualTo((long)Two);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(rows[1]).IsEqualTo((1, Ten));
        await Assert.That(rows[Two]).IsEqualTo((Two, Ten));
    }

    /// <summary>Deletes matching rows and truncates the remaining rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DeleteAndTruncate()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, 10), (2, 20), (3, 30)", CancellationToken.None);
        var deleted = await database.ExecuteSqlAsync("DELETE FROM source WHERE id = 2", CancellationToken.None);
        await Assert.That(deleted).IsEqualTo(1L);
        await Assert.That(database.Current.Open(Source).Current.Rows.ContainsKey(Two)).IsFalse();
        var truncated = await database.ExecuteSqlAsync("TRUNCATE TABLE source", CancellationToken.None);
        await Assert.That(truncated).IsEqualTo((long)Two);
        await Assert.That(database.Current.Open(Source).Current.Rows.IsEmpty).IsTrue();
    }

    /// <summary>Reads staged writes and rolls back the transaction when a duplicate key fails.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TransactionReadsWritesAndRollsBackDuplicate()
    {
        var database = await CreateAsync();
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, 10)", CancellationToken.None);
        await Assert.That(async () => await database.WriteAsync(
            static async (transaction, token) =>
            {
                var affected = await transaction.ExecuteSqlAsync("INSERT INTO source VALUES (2, 20)", token);
                await Assert.That(affected).IsEqualTo(1L);
                var row = await transaction.QuerySql("SELECT value FROM source WHERE id = 2", token).SingleAsync(token);
                await Assert.That(row[ValueColumn]).IsEqualTo(Twenty);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO source VALUES (1, 30)", token);
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        var rows = database.Current.Open(Source).Current.Rows;
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[1]).IsEqualTo((1, Ten));
        await Assert.That(rows.ContainsKey(Two)).IsFalse();
    }

    /// <summary>Builds a writable definition.</summary>
    /// <param name="name">Catalog table.</param>
    /// <returns>The mapped table.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TableDefinition<int, (int Id, int Value)> Define(string name) =>
        new TableDefinition<int, (int Id, int Value)>(name, static row => row.Id)
            .WithColumn("id", static row => row.Id)
            .WithColumn(ValueColumn, static row => row.Value)
            .WithRowFactory(static columns => ((int)columns["id"]!, (int)columns[ValueColumn]!));

    /// <summary>Creates empty test tables.</summary>
    /// <returns>The initialized database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.WriteAsync(
            static (transaction, token) =>
            {
                _ = transaction.Create(Source);
                _ = transaction.Create(Target);
                return ValueTask.CompletedTask;
            },
            CancellationToken.None);
        return database;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>SQL maintenance preserves committed storage and immutable readers.</summary>
public sealed class SqlCheckpointCallTests
{
    /// <summary>Default maintenance command.</summary>
    private const string Call = "CALL checkpoint()";

    /// <summary>Both calls persist committed data while old snapshots remain readable.</summary>
    /// <param name="function">Maintenance function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("checkpoint")]
    [Arguments("force_checkpoint")]
    public async Task CheckpointReopens(string function)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "checkpoint.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
                var pinned = file.Current;
                _ = await file.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
                await Assert.That(await file.ExecuteSqlAsync($"CALL {function}('reactivedb')", CancellationToken.None)).IsEqualTo(0L);
                await Assert.That(await pinned.QuerySql("SELECT id FROM items", CancellationToken.None).CountAsync()).IsEqualTo(0);
                await Assert.That(Directory.GetFiles($"{path}.wal", "*.wal")).IsEmpty();
                await Assert.That(async () => await file.ExecuteSqlAsync($"CALL {function}('missing')", CancellationToken.None)).Throws<KeyNotFoundException>();
                _ = await file.ExecuteSqlAsync("INSERT INTO items VALUES (2)", CancellationToken.None);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            const int count = 2;
            await Assert.That(await reopened.Current.QuerySql("SELECT id FROM items", CancellationToken.None).CountAsync()).IsEqualTo(count);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Catalog routing respects memory, selection, attachment policy and transaction ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CatalogAndTransactionRules()
    {
        var database = new Database();
        await using var connection = new DatabaseConnection(database);
        await connection.AttachAsync("writable", new Database(), false, CancellationToken.None);
        await connection.AttachAsync("readonly", new Database(), true, CancellationToken.None);
        await Assert.That(await database.ExecuteSqlAsync(Call, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await database.ExecuteSqlAsync("CALL checkpoint('REACTIVEDB')", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(async () => await database.ExecuteSqlAsync("CALL checkpoint('missing')", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(await connection.ExecuteSqlAsync(Call, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await connection.ExecuteSqlAsync("CALL force_checkpoint('reactivedb')", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await connection.ExecuteSqlAsync("CALL checkpoint('writable')", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(async () => await connection.ExecuteSqlAsync("CALL checkpoint('missing')", CancellationToken.None)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("CALL checkpoint('readonly')", CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await connection.ExecuteSqlAsync("BEGIN", CancellationToken.None);
        await Assert.That(async () => await connection.ExecuteSqlAsync("CALL force_checkpoint()", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(connection.InTransaction).IsTrue();
        _ = await connection.ExecuteSqlAsync("ROLLBACK", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("USE writable", CancellationToken.None);
        await Assert.That(await connection.ExecuteSqlAsync(Call, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(await connection.ExecuteSqlAsync("FORCE CHECKPOINT", CancellationToken.None)).IsEqualTo(0L);
    }

    /// <summary>Scripts recognize maintenance without treating function names inside literals as commands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScriptAndCancellation()
    {
        var database = new Database();
        await using var connection = new DatabaseConnection(database);
        var results = await connection.ExecuteScriptAsync("CALL checkpoint(); CALL force_checkpoint('reactivedb'); SELECT 1 AS n", CancellationToken.None);
        await Assert.That(results.Count).IsEqualTo(1);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await database.ExecuteSqlAsync(Call, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("CALL checkpoint(1)", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(await connection.ExecuteSqlAsync(Call, CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(SqlScriptParser.Parse(Call)).IsEqualTo(SqlScriptKind.Command);
    }

    /// <summary>Only complete literal-argument calls are maintenance commands.</summary>
    /// <param name="sql">Input statement.</param>
    /// <param name="recognized">Expected recognition.</param>
    /// <param name="catalog">Expected decoded argument.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Call, true, null)]
    [Arguments("CALL force_checkpoint('a''b');", true, "a'b")]
    [Arguments("CALL checkpoint(1)", false, null)]
    [Arguments("CALL checkpoint(NULL)", false, null)]
    [Arguments("CALL checkpoint('main','other')", false, null)]
    [Arguments("CALL checkpoint('reactivedb') trailing", false, null)]
    [Arguments("SELECT checkpoint()", false, null)]
    public async Task ParsesCalls(string sql, bool recognized, string? catalog)
    {
        await Assert.That(SqlCheckpoint.TryParse(sql, out var parsed)).IsEqualTo(recognized);
        await Assert.That(parsed).IsEqualTo(catalog);
    }
}

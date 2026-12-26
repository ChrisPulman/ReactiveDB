// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the lifetime and visibility of the CSV reject tables.</summary>
public sealed class CsvRejectScopeTests
{
    /// <summary>File query with one reject.</summary>
    private const string Load = "SELECT * FROM read_csv('data.csv', columns={'id':'INTEGER'}, ignore_errors=true, store_rejects=true)";

    /// <summary>Numbers of the stored rejects.</summary>
    private const string Stored = "SELECT query_id AS q, scan_id AS s FROM reactivedb_rejects()";

    /// <summary>First stored reject.</summary>
    private const string First = "q=Int64:1;s=Int64:1;";

    /// <summary>Second stored reject.</summary>
    private const string Second = "q=Int64:2;s=Int64:2;";

    /// <summary>Clears both tables.</summary>
    private const string Reset = "RESET REJECTS";

    /// <summary>Snapshots of a handle share the rejects, and another handle does not see them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BelongsToTheHandle()
    {
        using var root = await CreateAsync();
        var older = root.Database.Current;
        await Assert.That(await ReadAsync(older)).IsEmpty();
        _ = await root.ExecuteAsync("CREATE TABLE t(id INTEGER)");
        _ = await older.QueryFilesSqlAsync(Load, root.Path, CancellationToken.None).CountAsync();
        await Assert.That(await ReadAsync(older)).IsEqualTo(First);
        await Assert.That(await ReadAsync(root.Database.Current)).IsEqualTo(First);
        await Assert.That(await ReadAsync(root.Create().Current)).IsEmpty();
    }

    /// <summary>Each enumeration is a new query, and a bound catalog query keeps its rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EnumerationsAreSeparateQueries()
    {
        using var root = await CreateAsync();
        var query = root.Database.QueryFilesSqlAsync(Load, CancellationToken.None);
        _ = await query.CountAsync();
        var captured = root.Database.Current.QuerySql(Stored, CancellationToken.None);
        _ = await query.CountAsync();
        await Assert.That(await captured.CountAsync()).IsEqualTo(1);
        await Assert.That(await ReadAsync(root.Database.Current)).IsEqualTo($"{First}|{Second}");
    }

    /// <summary>The command clears both tables in every accepted spelling, and the numbers continue.</summary>
    /// <param name="sql">Reset command.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Reset)]
    [Arguments(" reset /* all */ rejects ; ")]
    public async Task ResetClears(string sql)
    {
        using var root = await CreateAsync();
        await LoadAsync(root.Database);
        _ = await root.ExecuteAsync(sql);
        await Assert.That(await ReadAsync(root.Database.Current)).IsEmpty();
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM reactivedb_reject_scans()")).IsEmpty();
        await LoadAsync(root.Database);
        await Assert.That(await ReadAsync(root.Database.Current)).IsEqualTo(Second);
    }

    /// <summary>Other forms of the command fail and keep the rejects.</summary>
    /// <param name="sql">Invalid command.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("RESET REJECT")]
    [Arguments("RESET GLOBAL REJECTS")]
    [Arguments("RESET REJECTS now")]
    [Arguments("SET REJECTS = 1")]
    public async Task InvalidResetKeepsRejects(string sql)
    {
        using var root = await CreateAsync();
        await LoadAsync(root.Database);
        await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<FormatException>();
        await Assert.That(await ReadAsync(root.Database.Current)).IsEqualTo(First);
    }

    /// <summary>A rollback keeps the rejects, and a reset inside the transaction stays in effect.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RollbackKeepsTheTables()
    {
        using var root = await CreateAsync();
        await Assert.That(async () => await root.Database.WriteAsync(
            async (transaction, token) =>
            {
                await LoadAsync(root.Database);
                await Assert.That(await transaction.QuerySql(Stored, token).CountAsync(token)).IsEqualTo(1);
                throw new InvalidOperationException("stop");
            },
            CancellationToken.None)).Throws<InvalidOperationException>().WithMessage("stop");
        await Assert.That(await ReadAsync(root.Database.Current)).IsEqualTo(First);
        await Assert.That(async () => await root.Database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync(Reset, token);
                throw new InvalidOperationException("stop");
            },
            CancellationToken.None)).Throws<InvalidOperationException>().WithMessage("stop");
        await Assert.That(await ReadAsync(root.Database.Current)).IsEmpty();
    }

    /// <summary>A connection script can read and clear the tables of its database, also around a rollback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScriptsReadAndClear()
    {
        using var root = await CreateAsync();
        await LoadAsync(root.Database);
        await using var connection = new DatabaseConnection(root.Database);
        await Assert.That(await connection.QuerySql(Stored, CancellationToken.None).CountAsync()).IsEqualTo(1);
        _ = await connection.ExecuteScriptAsync($"BEGIN; {Reset}; ROLLBACK", CancellationToken.None);
        await Assert.That(await connection.QuerySql(Stored, CancellationToken.None).CountAsync()).IsEqualTo(0);
    }

    /// <summary>The tables are not part of a stored database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReopenStartsEmpty()
    {
        using var root = await CreateAsync();
        var path = root.Combine("store.rdb");
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            file.FileTransferRoot = root.Path;
            _ = await file.ExecuteSqlAsync("CREATE TABLE t(id INTEGER)", CancellationToken.None);
            _ = await file.QueryFilesSqlAsync(Load, CancellationToken.None).CountAsync();
            await Assert.That(await ReadAsync(file.Current)).IsEqualTo(First);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(await ReadAsync(reopened.Current)).IsEmpty();
    }

    /// <summary>Creates a root with one valid and one invalid record.</summary>
    /// <returns>Owned root.</returns>
    private static async Task<TransferRoot> CreateAsync()
    {
        var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(CsvOptionFile.Name), "id\n1\nx\n");
        return root;
    }

    /// <summary>Stores one reject.</summary>
    /// <param name="database">Handle.</param>
    /// <returns>Load completion.</returns>
    private static async Task LoadAsync(Database database) => _ = await database.QueryFilesSqlAsync(Load, CancellationToken.None).CountAsync();

    /// <summary>Reads the numbers of the stored rejects.</summary>
    /// <param name="snapshot">Catalog.</param>
    /// <returns>Formatted rows.</returns>
    private static async Task<string> ReadAsync(DatabaseSnapshot snapshot) => string.Join('|', await TransferRoot.RowsAsync(snapshot, Stored));
}

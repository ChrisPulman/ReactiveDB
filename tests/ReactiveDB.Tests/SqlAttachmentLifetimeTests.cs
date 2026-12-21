// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies connection and borrowed catalog lifetimes.</summary>
public sealed class SqlAttachmentLifetimeTests
{
    /// <summary>Alias used by the fixture.</summary>
    private const string Alias = "other";

    /// <summary>Detaching or disposing leaves borrowed in-memory databases usable.</summary>
    /// <param name="detach">Whether to detach before disposing the connection.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BorrowedDatabasesRemainUsable(bool detach)
    {
        var primary = new Database();
        var borrowed = new Database();
        var connection = new DatabaseConnection(primary);
        await connection.AttachAsync(Alias, borrowed, false, CancellationToken.None);
        if (detach)
        {
            await connection.DetachAsync(Alias, CancellationToken.None);
        }

        await connection.DisposeAsync();
        await connection.DisposeAsync();
        _ = await primary.ExecuteSqlAsync("CREATE TABLE primary_table (id INTEGER)", CancellationToken.None);
        _ = await borrowed.ExecuteSqlAsync("CREATE TABLE borrowed_table (id INTEGER)", CancellationToken.None);
        await Assert.That(await primary.ExecuteSqlAsync("INSERT INTO primary_table VALUES (1)", CancellationToken.None)).IsEqualTo(1L);
        await Assert.That(await borrowed.ExecuteSqlAsync("INSERT INTO borrowed_table VALUES (1)", CancellationToken.None)).IsEqualTo(1L);
    }

    /// <summary>Detaching or disposing leaves both borrowed file handles usable.</summary>
    /// <param name="detach">Whether to detach before disposing the connection.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task BorrowedFilesRemainUsable(bool detach) => WithPathAsync(async path =>
    {
        var otherPath = Path.Combine(Path.GetDirectoryName(path)!, "other.dbrx");
        await using var primary = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await using var borrowed = await DatabaseFile.OpenAsync(otherPath, new(), CancellationToken.None);
        var connection = new DatabaseConnection(primary);
        await connection.AttachAsync(Alias, borrowed, false, CancellationToken.None);
        if (detach)
        {
            await connection.DetachAsync(Alias, CancellationToken.None);
        }

        await connection.DisposeAsync();
        await connection.DisposeAsync();
        _ = await primary.ExecuteSqlAsync("CREATE TABLE primary_table (id INTEGER)", CancellationToken.None);
        _ = await borrowed.ExecuteSqlAsync("CREATE TABLE borrowed_table (id INTEGER)", CancellationToken.None);
        await Assert.That(await primary.ExecuteSqlAsync("INSERT INTO primary_table VALUES (1)", CancellationToken.None)).IsEqualTo(1L);
        await Assert.That(await borrowed.ExecuteSqlAsync("INSERT INTO borrowed_table VALUES (1)", CancellationToken.None)).IsEqualTo(1L);
    });

    /// <summary>Closed connections reject new operations, including eagerly captured queries.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DisposedConnectionRejectsOperations()
    {
        var connection = new DatabaseConnection(new Database());
        await connection.DisposeAsync();
        await connection.DisposeAsync();
        await Assert.That(() => connection.QuerySql("SELECT 1", CancellationToken.None)).Throws<ObjectDisposedException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("CREATE TABLE t (id INTEGER)", CancellationToken.None)).Throws<ObjectDisposedException>();
        await Assert.That(async () => await connection.ExecuteReturningAsync("INSERT INTO t VALUES (1) RETURNING id", CancellationToken.None)).Throws<ObjectDisposedException>();
        await Assert.That(async () => await connection.AttachAsync(Alias, new Database(), false, CancellationToken.None)).Throws<ObjectDisposedException>();
        await Assert.That(async () => await connection.DetachAsync(Alias, CancellationToken.None)).Throws<ObjectDisposedException>();
    }
}

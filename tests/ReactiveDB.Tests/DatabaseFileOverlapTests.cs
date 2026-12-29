// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks storage behavior when operations overlap or name the same file differently.</summary>
public sealed class DatabaseFileOverlapTests
{
    /// <summary>One-column table.</summary>
    private const string Create = "CREATE TABLE t (id INTEGER)";

    /// <summary>Row count.</summary>
    private const string Count = "SELECT count(*) FROM t";

    /// <summary>Bound on each wait.</summary>
    private static readonly TimeSpan Deadline = TestHangGuard.Duration;

    /// <summary>A checkpoint waits for a commit that is still being confirmed instead of reporting a failed barrier.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CheckpointWaitsForConfirmation() => SqlCatalogTestHelpers.WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        using var reached = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var calls = new ScriptedBarrierCalls();
        await using var database = await DatabaseFile.OpenCoreAsync(path, new(), DatabaseFile.WriteFileAsync, CheckpointPages.WriteAsync, new(calls), token);
        _ = await database.ExecuteSqlAsync(Create, token);
        calls.FailDirectory = directory =>
        {
            reached.Set();
            _ = release.Wait(Deadline);
            return directory.Length == 0;
        };
        var commit = Task.Run(async () => await database.ExecuteSqlAsync("INSERT INTO t VALUES (1)", token), token);
        await Assert.That(await Task.Run(() => reached.Wait(Deadline), token)).IsTrue();
        var checkpoint = Task.Run(async () => await database.CheckpointAsync(token), token);
        const int observation = 200;
        await Assert.That(await Task.WhenAny(checkpoint, Task.Delay(observation, token))).IsNotSameReferenceAs(checkpoint);
        release.Set();
        await Assert.That(await commit.WaitAsync(Deadline)).IsEqualTo(1L);
        await checkpoint.WaitAsync(Deadline);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(database.Current, Count)).IsEqualTo("1");
    });

    /// <summary>A symbolic link opens the same history and the same lock as its target.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task SymbolicLinkOpensItsTarget() => SqlCatalogTestHelpers.WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        var link = $"{path}.link.dbrx";
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(Create, token);
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1), (2)", token);
            _ = File.CreateSymbolicLink(link, path);
            await Assert.That(async () => await DatabaseFile.OpenAsync(link, new(), token)).Throws<IOException>();
        }

        await using (var linked = await DatabaseFile.OpenAsync(link, new(), token))
        {
            await Assert.That(await SqlCatalogTestHelpers.ReadAsync(linked.Current, Count)).IsEqualTo("2");
            _ = await linked.ExecuteSqlAsync("INSERT INTO t VALUES (3)", token);
            await linked.CheckpointAsync(token);
        }

        await Assert.That(new FileInfo(link).LinkTarget).IsNotNull();
        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(reopened.Current, Count)).IsEqualTo("3");
    });

    /// <summary>A link that is named without its extension also opens the history and the lock of its target.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ExtensionlessLinkOpensItsTarget() => SqlCatalogTestHelpers.WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        var name = Path.Combine(Path.GetDirectoryName(path)!, "alias");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync(Create, token);
            _ = File.CreateSymbolicLink($"{name}.dbrx", path);
            await Assert.That(async () => await DatabaseFile.OpenAsync(name, new(), token)).Throws<IOException>();
            await Assert.That(async () => await DatabaseIntegrity.CheckAsync(name, new(), token)).Throws<IOException>();
        }

        await using (var linked = await DatabaseFile.OpenAsync(name, new(), token))
        {
            _ = await linked.ExecuteSqlAsync("INSERT INTO t VALUES (3)", token);
        }

        await Assert.That(Directory.Exists($"{name}.dbrx.wal")).IsFalse();
        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(reopened.Current, Count)).IsEqualTo("1");
    });

    /// <summary>A backup refuses a destination whose old journal would be replayed into it.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task BackupRefusesAnOldJournal() => SqlCatalogTestHelpers.WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Create, token);
        _ = Directory.CreateDirectory($"{path}.wal");
        await Assert.That(async () => await DatabaseBackup.WriteAsync(database.Current, path, new(), token)).Throws<IOException>();
        await Assert.That(File.Exists(path)).IsFalse();
        Directory.Delete($"{path}.wal");
        await DatabaseBackup.WriteAsync(database.Current, path, new(), token);
        await Assert.That(File.Exists(path)).IsTrue();
    });

    /// <summary>A transaction without changes publishes no version, does not notify and cannot conflict.</summary>
    /// <param name="work">Statements between BEGIN and COMMIT.</param>
    /// <param name="published">Whether the transaction has changes.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT count(*) FROM t", false)]
    [Arguments("SAVEPOINT s; INSERT INTO t VALUES (5); ROLLBACK TO s", false)]
    [Arguments("INSERT INTO t VALUES (5)", true)]
    [Arguments("DROP TABLE spare", true)]
    [Arguments("SELECT nextval('ids')", true)]
    [Arguments("CREATE SCHEMA extra", true)]
    public async Task ReadOnlyCommitPublishesNothing(string work, bool published)
    {
        var token = CancellationToken.None;
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TABLE t (id INTEGER); CREATE TABLE spare (id INTEGER); CREATE SEQUENCE ids");
        await using var pool = new DatabaseConnectionPool(database, 1);
        await using var direct = new DatabaseConnection(database);
        await using var pooled = await pool.RentAsync();
        var version = database.Current.Version;
        _ = await direct.ExecuteScriptAsync($"BEGIN; {work}; COMMIT", token);
        await Assert.That(database.Current.Version).IsEqualTo(published ? version + 1 : version);

        _ = await pooled.ExecuteSqlAsync("BEGIN", token);
        await Assert.That(await pooled.QuerySql(Count, token).CountAsync()).IsEqualTo(1);
        if (published)
        {
            _ = await pooled.ExecuteSqlAsync("INSERT INTO t VALUES (6)", token);
        }

        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (7)", token);
        if (published)
        {
            await Assert.That(async () => await pooled.ExecuteSqlAsync("COMMIT", token)).Throws<InvalidOperationException>();
            _ = await pooled.ExecuteSqlAsync("ROLLBACK", token);
            return;
        }

        _ = await pooled.ExecuteSqlAsync("COMMIT", token);
        await Assert.That(pooled.InTransaction).IsFalse();
    }
}

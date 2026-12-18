// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises database-local SQL extension activation and handle lifetimes.</summary>
public sealed class DatabaseExtensionCommandTests
{
    /// <summary>Spatial load command.</summary>
    private const string Load = "LOAD spatial";

    /// <summary>Unbound spatial query.</summary>
    private const string PointQuery = "SELECT ST_Point(1,2)";

    /// <summary>Installation does not bind functions or publish catalog changes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MemoryActivation()
    {
        var database = new Database();
        var original = database.Current;
        await Assert.That(async () => await original.QuerySql("SELECT ST_X(ST_Point(1,2))", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(await database.ExecuteSqlAsync("INSTALL spatial", CancellationToken.None)).IsEqualTo(0L);
        await Assert.That(async () => await original.QuerySql(PointQuery, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(original.Extensions!.Dispatcher.Installed).Contains("spatial");
        await Assert.That(await database.ExecuteSqlAsync(Load, CancellationToken.None)).IsEqualTo(0L);
        _ = await database.ExecuteSqlAsync("INSTALL AND LOAD spatial;", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("FORCE INSTALL spatial", CancellationToken.None);
        await Assert.That(ReferenceEquals(original, database.Current)).IsTrue();
        await Assert.That(original.Changed.Task.IsCompleted).IsFalse();
        await Assert.That(database.Current.Version).IsEqualTo(0L);
        var row = await original.QuerySql("SELECT ST_X(ST_Point(1,2)) AS x", CancellationToken.None).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo(1D);
        _ = await database.ExecuteSqlAsync("CREATE TABLE points (x DOUBLE)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO points SELECT ST_X(ST_Point(1,2))", CancellationToken.None);
        var stored = await database.Current.QuerySql("SELECT x FROM points", CancellationToken.None).SingleAsync();
        await Assert.That(stored["x"]).IsEqualTo(1D);
        await Assert.That(ReferenceEquals(original.Extensions, database.Current.Extensions)).IsTrue();
        await Assert.That(static async () => await new Database().Current.QuerySql(PointQuery, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Cancellation and malformed commands leave activation unpublished.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MemoryFailures()
    {
        var database = new Database();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(async () => await database.ExecuteSqlAsync("INSTALL AND LOAD spatial", source.Token)).Throws<OperationCanceledException>();
        await Assert.That(database.Current.Extensions!.Capture()).IsNull();
        await Assert.That(database.Current.Extensions.Dispatcher.Installed).IsEmpty();
        await Assert.That(async () => await database.ExecuteSqlAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("LOAD missing", CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("LOAD spatial; SELECT 1", CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(database.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Control commands leave files, versions and pending watches untouched.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FileActivation()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "spatial.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                using var source = new CancellationTokenSource();
                await using var watch = database.WatchAsync(source.Token).GetAsyncEnumerator();
                await Assert.That(await watch.MoveNextAsync()).IsTrue();
                var pending = watch.MoveNextAsync().AsTask();
                var original = database.Current;
                _ = await database.ExecuteSqlAsync("INSTALL spatial", CancellationToken.None);
                await Assert.That(async () => await original.QuerySql(PointQuery, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
                _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
                await Assert.That(pending.IsCompleted).IsFalse();
                await Assert.That(ReferenceEquals(original, database.Current)).IsTrue();
                await Assert.That(File.Exists(path)).IsFalse();
                await Assert.That(Directory.Exists($"{path}.wal")).IsFalse();
                _ = await database.ExecuteSqlAsync("CREATE TABLE points (x DOUBLE)", CancellationToken.None);
                await Assert.That(await pending).IsTrue();
                _ = await database.ExecuteSqlAsync("INSERT INTO points SELECT ST_X(ST_Point(1,2))", CancellationToken.None);
                var version = database.Current.Version;
                var checkpoint = await File.ReadAllBytesAsync(path);
                var segments = Directory.GetFiles($"{path}.wal");
                _ = await database.ExecuteSqlAsync("INSTALL AND LOAD spatial", CancellationToken.None);
                await Assert.That(database.Current.Version).IsEqualTo(version);
                await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(checkpoint);
                await Assert.That(Directory.GetFiles($"{path}.wal")).IsEquivalentTo(segments);
                var row = await database.Current.QuerySql("SELECT ST_X(ST_Point(x,2)) AS x FROM points", CancellationToken.None).SingleAsync();
                await Assert.That(row["x"]).IsEqualTo(1D);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Extensions!.Capture()).IsNull();
            await Assert.That(async () => await reopened.Current.QuerySql(PointQuery, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
            _ = await reopened.ExecuteSqlAsync(Load, CancellationToken.None);
            var restored = await reopened.Current.QuerySql("SELECT ST_X(ST_Point(x,2)) AS x FROM points", CancellationToken.None).SingleAsync();
            await Assert.That(restored["x"]).IsEqualTo(1D);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Standalone transaction catalogs continue working without an owning extension scope.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DetachedTransaction()
    {
        var snapshot = new DatabaseSnapshot(0, System.Collections.Immutable.ImmutableDictionary<string, ITableState>.Empty);
        var transaction = new DatabaseTransaction(snapshot, false);
        _ = await transaction.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
        _ = await transaction.ExecuteSqlAsync("WITH source AS (SELECT 1 AS id) INSERT INTO items SELECT id FROM source", CancellationToken.None);
        _ = await transaction.ExecuteSqlAsync("CREATE VIEW identifiers AS SELECT id FROM items", CancellationToken.None);
        var row = await transaction.QuerySql("SELECT id FROM identifiers", CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(1);
        await Assert.That(transaction.Freeze().Extensions).IsNull();
        await Assert.That(() => transaction.QuerySql(PointQuery, CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Cancelled and disposed file handles cannot activate extensions.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FileFailures()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "spatial.dbrx");
        try
        {
            await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            using var source = new CancellationTokenSource();
            await source.CancelAsync();
            await Assert.That(async () => await database.ExecuteSqlAsync(Load, source.Token)).Throws<OperationCanceledException>();
            await Assert.That(database.Current.Extensions!.Capture()).IsNull();
            await Assert.That(async () => await database.ExecuteSqlAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
            await Assert.That(async () => await database.ExecuteSqlAsync("LOAD missing", CancellationToken.None)).Throws<ArgumentException>();
            await Assert.That(async () => await database.ExecuteSqlAsync("LOAD spatial; SELECT 1", CancellationToken.None)).Throws<NotSupportedException>();
            _ = await database.ExecuteSqlAsync(Load, CancellationToken.None);
            var deferred = database.Current.QuerySql("SELECT ST_X(ST_Point(1,2)) AS x", CancellationToken.None);
            await database.DisposeAsync();
            await Assert.That(database.Current.Extensions.Capture()).IsNull();
            var row = await deferred.SingleAsync();
            await Assert.That(row["x"]).IsEqualTo(1D);
            await Assert.That(async () => await database.ExecuteSqlAsync(Load, CancellationToken.None)).Throws<ObjectDisposedException>();
            await database.DisposeAsync();
        }
        finally
        {
            directory.Delete(true);
        }
    }
}

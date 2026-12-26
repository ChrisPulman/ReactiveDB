// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>OPS-12 verifies bounded, value-free observations.</summary>
public sealed class SqlDiagnosticLogTests
{
    /// <summary>Expected Messages literal.</summary>
    private const string Messages = "SELECT message FROM reactivedb_logs()";

    /// <summary>Session log scan.</summary>
    private const string Logs = "SELECT * FROM reactivedb_logs()";

    /// <summary>Session counters.</summary>
    private const string Status = "SELECT * FROM reactivedb_log_status()";

    /// <summary>Enables session logging.</summary>
    private const string Enable = "SET enable_logging=true";

    /// <summary>Evicts oldest first and never logs log scans, even on cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundedAndCancellable()
    {
        const int capacity = 2;
        var db = new Database();
        var snapshot = db.Current;
        _ = await ReadAsync(snapshot, "SELECT 0");
        await Assert.That(await ReadAsync(snapshot, Logs)).IsEmpty();
        _ = await db.ExecuteSqlAsync("SET logging_capacity=2", default);
        _ = await db.ExecuteSqlAsync(Enable, default);
        var query = snapshot.QuerySql("SELECT current_query_id() AS id FROM range(2)", default);
        using var bind = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        _ = await snapshot.QuerySql("SELECT 42 AS answer", bind.Token).FirstAsync(consumer.Token);
        _ = await query.FirstAsync();
        _ = await query.ToArrayAsync();
        var a = (await query.ToArrayAsync())[0]["id"];
        var b = (await query.ToArrayAsync())[0]["id"];
        var rows = await snapshot.QuerySql(Logs, default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(capacity);
        await Assert.That(rows[0]["query_id"]).IsEqualTo(a);
        await Assert.That(rows[1]["query_id"]).IsEqualTo(b);
        await Assert.That(rows[1]["row_count"]).IsEqualTo((long)capacity);
        using var stop = new CancellationTokenSource();
        await using var cursor = snapshot.QuerySql(Logs, stop.Token).GetAsyncEnumerator(stop.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await stop.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        var status = await snapshot.QuerySql(Status, default).SingleAsync();
        await Assert.That(status["dropped_events"]).IsEqualTo(1L);
        await Assert.That(status["retained_events"]).IsEqualTo(capacity);
        _ = await db.ExecuteSqlAsync("SET logging_capacity=1", default);
        await Assert.That((await snapshot.QuerySql(Status, default).SingleAsync())["dropped_events"]).IsEqualTo((long)capacity);
        await Assert.That(await ReadAsync(snapshot, "SELECT 42")).IsEqualTo("42");
    }

    /// <summary>Only safe classifications reach the file. A missing host grant affects counters alone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SafeSinksAsync() => WithPathAsync(static async path =>
    {
        var db = new Database();
        var snapshot = db.Current;
        _ = await db.ExecuteSqlAsync("SET logging_storage='file'", default);
        _ = await db.ExecuteSqlAsync(Enable, default);
        await Assert.That(await ReadAsync(snapshot, "SELECT 7")).IsEqualTo("7");
        await Assert.That((await snapshot.QuerySql(Status, default).SingleAsync())["sink_failures"]).IsEqualTo(1L);
        var directory = Path.GetDirectoryName(path)!;
        snapshot.SetLogDirectory(directory);
        _ = await db.ExecuteSqlAsync("SET logging_level='debug'", default);
        _ = await db.ExecuteSqlAsync("SET logging_component='query'", default);
        const string secret = "never_store_this";
        _ = await ReadAsync(snapshot, $"SELECT 'https://user:{secret}@example.invalid'");
        _ = await db.ExecuteSqlAsync("SET logging_level='error'", default);
        _ = await ReadAsync(snapshot, "SELECT 2");
        await Assert.That(async () => await ReadAsync(snapshot, $"SELECT * FROM {secret}")).Throws<KeyNotFoundException>();
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        await Assert.That(async () => await snapshot.QuerySql("SELECT 8", stop.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        var contents = await File.ReadAllTextAsync(Path.Combine(directory, SqlLogSink.FileName));
        await Assert.That(contents).DoesNotContain(secret);
        await Assert.That(contents).Contains("query failed");
        await Assert.That(contents).Contains("query cancelled");
        await Assert.That(await ReadAsync(snapshot, Messages)).IsEqualTo("fetch,parse,bound,execute,fetch,failed,cancelled");
    });

    /// <summary>Captures the execution account within the statement scope.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResourceCounters()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("SET query_memory_bytes=65536", default);
        _ = await db.ExecuteSqlAsync(Enable, default);
        _ = await ReadAsync(db.Current, "SELECT i FROM range(10000) t(i) ORDER BY i DESC");
        var entry = await db.Current.QuerySql(Logs, default).SingleAsync();
        await Assert.That((long)entry["peak_buffered_bytes"]!).IsGreaterThan(0);
        await Assert.That((long)entry["spill_bytes"]!).IsGreaterThan(0);
    }

    /// <summary>Handles deferred errors and disabled logging during a live stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FetchErrors()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(Enable, default);
        using var stop = new CancellationTokenSource();
        var query = db.Current.QuerySql("SELECT * FROM range(100)", stop.Token);
        await using var cursor = query.GetAsyncEnumerator(stop.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await stop.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(await ReadAsync(db.Current, Messages)).IsEqualTo("cancelled");
        var active = db.Current.QuerySql("SELECT 1", default);
        _ = await db.ExecuteSqlAsync("RESET enable_logging", default);
        _ = await active.ToArrayAsync();
        await Assert.That(await ReadAsync(db.Current, Messages)).IsEqualTo("cancelled");
    }

    /// <summary>Mutations and checkpoints share session counters. Logging state is transient.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReopenAsync() => WithPathAsync(static async path =>
    {
        await using (var file = await DatabaseFile.OpenAsync(path, new(), default))
        {
            _ = await file.ExecuteSqlAsync(Enable, default);
            _ = await file.ExecuteSqlAsync("CREATE TABLE durable(i INTEGER)", default);
            _ = await file.ExecuteSqlAsync("SET logging_component='storage'", default);
            _ = await ReadAsync(file.Current, "SELECT 1");
            await file.CheckpointAsync(default);
            await Assert.That(await ReadAsync(file.Current, Messages)).IsEqualTo("statement,checkpoint");
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), default);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT count(*) FROM durable")).IsEqualTo("0");
        await Assert.That(await ReadAsync(reopened.Current, Logs)).IsEmpty();
    });
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>OPS-12 records failures, deadlines, transaction ends and shutdown with identities that join them.</summary>
public sealed class SqlDiagnosticEventTests
{
    /// <summary>Enables all events.</summary>
    private const string Debug = "SET logging_level='debug'; SET enable_logging=true;";

    /// <summary>Transaction identity field.</summary>
    private const string Context = "context_id";

    /// <summary>A value that must never be in an event.</summary>
    private const string Secret = "hidden_value";

    /// <summary>Statements of a transaction share its context, and each has its own query identity.</summary>
    /// <param name="persistent">Whether the database has a file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Correlates(bool persistent) => WithPathAsync(async path =>
    {
        await using var file = persistent ? await DatabaseFile.OpenAsync(path, new(), CancellationToken.None) : null;
        var memory = new Database();
        await RunAsync($"{Debug} CREATE TABLE t (a VARCHAR PRIMARY KEY)");
        var known = (await EventsAsync(Snapshot())).Count;
        await RunAsync("INSERT INTO t VALUES ('a'); INSERT INTO t VALUES ('b')");
        await Assert.That(async () => await RunAsync($"INSERT INTO t VALUES ('{Secret}'); INSERT INTO t VALUES ('a')")).Throws<InvalidOperationException>();
        var events = (await EventsAsync(Snapshot()))[known..];
        await Assert.That(Join(events)).IsEqualTo("info statement,info statement,debug commit,info statement,error failed,info rollback");
        const int second = 3;
        for (var index = 0; index < events.Count; index++)
        {
            await Assert.That(events[index][Context]).IsEqualTo(events[index < second ? 0 : second][Context]);
            await Assert.That(events[index]["session_id"]).IsEqualTo(events[0]["session_id"]);
        }

        await Assert.That(events[0][Context]).IsNotEqualTo(events[second][Context]);
        await Assert.That(events[0]["query_id"]).IsNotEqualTo(events[1]["query_id"]);
        foreach (var entry in events)
        {
            await Assert.That(string.Join(' ', entry.Values)).DoesNotContain(Secret);
        }

        DatabaseSnapshot Snapshot() => file?.Current ?? memory.Current;

        async Task RunAsync(string sql) => _ = file is null
            ? await memory.ExecuteBatchAsync(sql, CancellationToken.None)
            : await file.ExecuteBatchAsync(sql, CancellationToken.None);
    });

    /// <summary>A timeout and a cancellation have different labels, also when a cancellation wraps a timeout.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClassifiesFailures()
    {
        var database = new Database();
        await SetupAsync(database, "SET logging_level='error'; SET enable_logging=true;");
        var log = database.Current.RandomState.ActiveLog!;
        Exception[] errors =
        [
            new TimeoutException(Secret), new TaskCanceledException(Secret, new TimeoutException()), new OperationCanceledException(Secret), new FormatException(Secret),
        ];
        foreach (var error in errors)
        {
            log.Failed(new(), "query", error);
        }

        await Assert.That(await ReadAsync(database.Current, "SELECT message FROM reactivedb_logs()")).IsEqualTo("timeout,timeout,cancelled,failed");
    }

    /// <summary>The retry deadline is a timeout. A caller that cancels is not.</summary>
    /// <param name="persistent">Whether the database has a file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RetryDeadline(bool persistent) => WithPathAsync(async path =>
    {
        const string setup = "SET logging_component='transaction'; SET logging_level='error'; SET enable_logging=true;";
        const int deadline = 50;
        var options = new DatabaseWriteRetryOptions(1, TimeSpan.Zero, TimeSpan.FromMilliseconds(deadline));
        await using var file = persistent ? await DatabaseFile.OpenAsync(path, new(), CancellationToken.None) : null;
        var memory = new Database();
        _ = file is null ? await memory.ExecuteBatchAsync(setup, CancellationToken.None) : await file.ExecuteBatchAsync(setup, CancellationToken.None);
        await Assert.That(() => WriteAsync(options, CancellationToken.None)).Throws<OperationCanceledException>();
        const string messages = "SELECT message FROM reactivedb_logs()";
        await Assert.That(await ReadAsync(file?.Current ?? memory.Current, messages)).IsEqualTo("timeout");
        using var stop = new CancellationTokenSource();
        await stop.CancelAsync();
        await Assert.That(() => WriteAsync(new(1, TimeSpan.Zero, TimeSpan.FromMinutes(1)), stop.Token)).Throws<OperationCanceledException>();
        await Assert.That(await ReadAsync(file?.Current ?? memory.Current, messages)).IsEqualTo("timeout");

        async Task WriteAsync(DatabaseWriteRetryOptions limits, CancellationToken token) => _ = file is null
            ? await memory.WriteWithRetryAsync(static async (_, _, wait) => await Task.Delay(Timeout.InfiniteTimeSpan, wait), limits, token)
            : await file.WriteWithRetryAsync(static async (_, _, wait) => await Task.Delay(Timeout.InfiniteTimeSpan, wait), limits, token);
    });

    /// <summary>The first disposal records one shutdown event in the log file.</summary>
    /// <param name="enabled">Whether logging is on.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShutdownOnce(bool enabled) => WithPathAsync(async path =>
    {
        var directory = Path.GetDirectoryName(path)!;
        var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        file.Current.SetLogDirectory(directory);
        _ = await file.ExecuteBatchAsync($"SET logging_storage='file'; SET enable_logging={(enabled ? "true" : "false")}; CREATE TABLE {Secret} (i INTEGER)", CancellationToken.None);
        await file.DisposeAsync();
        await file.DisposeAsync();
        var log = Path.Combine(directory, SqlLogSink.FileName);
        await Assert.That(File.Exists(log)).IsEqualTo(enabled);
        if (enabled)
        {
            var text = await File.ReadAllTextAsync(log);
            await Assert.That(text.Split("storage shutdown").Length - 1).IsEqualTo(1);
            await Assert.That(text).DoesNotContain(Secret);
        }
    });

    /// <summary>Reads all events.</summary>
    /// <param name="snapshot">Database state.</param>
    /// <returns>Events, oldest first.</returns>
    private static async Task<List<Row>> EventsAsync(DatabaseSnapshot snapshot) => await snapshot.QuerySql("SELECT * FROM reactivedb_logs()", CancellationToken.None).ToListAsync();

    /// <summary>Lists the severity and label of each event.</summary>
    /// <param name="events">Events.</param>
    /// <returns>Comma-separated text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Join(List<Row> events) => string.Join(',', events.ConvertAll(static entry => $"{entry["severity"]} {entry["message"]}"));
}

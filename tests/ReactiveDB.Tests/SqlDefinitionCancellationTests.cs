// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks DDL-15: cancelled definitions expose the old catalog or the complete new one.</summary>
public sealed class SqlDefinitionCancellationTests
{
    /// <summary>Copies a table.</summary>
    private const string Copy = "CREATE TABLE copy AS SELECT id, v FROM source";

    /// <summary>Builds a unique index.</summary>
    private const string Index = "CREATE UNIQUE INDEX by_v ON source (v)";

    /// <summary>Rewrites every row.</summary>
    private const string Alter = "ALTER TABLE source ALTER COLUMN v TYPE BIGINT USING v + 1";

    /// <summary>Summarizes tables, indexes, the rewritten type and stored values.</summary>
    private const string State = "SELECT (SELECT count(*) FROM information_schema.tables) AS tables, (SELECT count(*) FROM reactivedb_indexes()) AS indexes, "
        + "(SELECT data_type FROM information_schema.columns WHERE table_name = 'source' AND column_name = 'v') AS type, count(*) AS n, min(v) AS low FROM source";

    /// <summary>State before each definition.</summary>
    private const string Original = "1|1|INTEGER|5000|0";

    /// <summary>Creates enough rows for cancellation to land inside the definition.</summary>
    private const string Setup = "CREATE TABLE source (id INTEGER PRIMARY KEY, v INTEGER); INSERT INTO source SELECT i AS id, i AS v FROM range(5000) r(i)";

    /// <summary>Cancels after the definition is staged and immediately before it is published.</summary>
    /// <param name="sql">Definition.</param>
    /// <param name="completed">State after an uncancelled retry.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(Copy, "2|1|INTEGER|5000|0")]
    [Arguments(Index, "1|2|INTEGER|5000|0")]
    [Arguments(Alter, "1|1|BIGINT|5000|1")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CancellationBeforePublicationKeepsCatalog(string sql, string completed) => WithPathAsync(async path =>
    {
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await file.ExecuteBatchAsync(Setup, CancellationToken.None);
            var before = file.Current;
            using var cancellation = new CancellationTokenSource();
            await Assert.That(async () => await file.WriteAsync(
                async (transaction, token) =>
                {
                    _ = await transaction.ExecuteSqlAsync(sql, token);
                    await cancellation.CancelAsync();
                },
                cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(file.Current).IsSameReferenceAs(before);
        }

        await using (var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await Assert.That(await SqlCriterionRows.ReadAsync(reopened.Current, State)).IsEqualTo(Original);
            _ = await reopened.ExecuteSqlAsync(sql, CancellationToken.None);
            await reopened.CheckpointAsync(CancellationToken.None);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(restored.Current, State)).IsEqualTo(completed);
    });

    /// <summary>Accepts either complete state for any cancellation time, and recovers the same state.</summary>
    /// <param name="sql">Definition.</param>
    /// <param name="completed">State when the definition commits first.</param>
    /// <param name="delay">Milliseconds before cancellation.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(Copy, "2|1|INTEGER|5000|0", 1)]
    [Arguments(Copy, "2|1|INTEGER|5000|0", 8)]
    [Arguments(Index, "1|2|INTEGER|5000|0", 1)]
    [Arguments(Index, "1|2|INTEGER|5000|0", 8)]
    [Arguments(Alter, "1|1|BIGINT|5000|1", 1)]
    [Arguments(Alter, "1|1|BIGINT|5000|1", 8)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CancellationDuringDefinitionIsAtomic(string sql, string completed, int delay) => WithPathAsync(async path =>
    {
        string expected;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await file.ExecuteBatchAsync(Setup, CancellationToken.None);
            using var cancellation = new CancellationTokenSource(delay);
            expected = await TryDefineAsync(file, sql, cancellation.Token) ? completed : Original;
            await Assert.That(await SqlCriterionRows.ReadAsync(file.Current, State)).IsEqualTo(expected);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(reopened.Current, State)).IsEqualTo(expected);
    });

    /// <summary>Cancels a table copy at a fixed source row.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CopyStopsAtCancelledRow()
    {
        const int stop = 3;
        var calls = 0;
        using var cancellation = new CancellationTokenSource();
        var function = ApplicationScalarFunction.Create<int, int>(
            "app_stop",
            value =>
            {
                calls++;
                if (calls == stop)
                {
                    cancellation.Cancel();
                }

                return value;
            });
        var database = new Database([new ApplicationScalarExtension("stopper", "1.0.0", [function])]);
        _ = await database.ExecuteSqlAsync("LOAD stopper", CancellationToken.None);
        _ = await database.ExecuteBatchAsync(Setup, CancellationToken.None);
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync("CREATE TABLE copy AS SELECT app_stop(id) AS id FROM source", cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(stop);
        await Assert.That(database.Current).IsSameReferenceAs(before);
    }

    /// <summary>Runs a definition that may be cancelled.</summary>
    /// <param name="file">Open file.</param>
    /// <param name="sql">Definition.</param>
    /// <param name="token">Timed cancellation.</param>
    /// <returns>Whether the definition committed.</returns>
    private static async Task<bool> TryDefineAsync(DatabaseFile file, string sql, CancellationToken token)
    {
        try
        {
            _ = await file.ExecuteSqlAsync(sql, token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Live source migration publication and validation boundaries.</summary>
public sealed class SqliteLiveMigrationTests
{
    /// <summary>Number of source rows.</summary>
    private const int SourceRows = 2;

    /// <summary>Number of source columns.</summary>
    private const int SourceColumns = 3;

    /// <summary>Duplicate-key failure selector.</summary>
    private const int DuplicateFailure = 3;

    /// <summary>Source relation name.</summary>
    private const string SourceTable = "source_rows";

    /// <summary>Fixture payload.</summary>
    private static readonly byte[] Payload = [1];

    /// <summary>Typed destination identity.</summary>
    private static readonly TableDefinition<long, long> Keys = new("live_keys", static row => row);

    /// <summary>Preserves typed values and bounded batch publication.</summary>
    /// <param name="atomic">Whether publication is atomic.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TypedRowsAndBatching(bool atomic)
    {
        var connection = Source();
        var source = new RelationalDatabase(() => connection);
        var destination = new Database();
        var result = await SqliteLiveMigration.ImportAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            static row => (long)row["id"]!,
            new() { Atomic = atomic, BatchRows = 1, ExpectedRows = SourceRows, ExpectedColumns = SourceColumns },
            default);
        await Assert.That(result.Rows).IsEqualTo((long)SourceRows);
        await Assert.That(result.Batches).IsEqualTo((long)SourceRows);
        await Assert.That(result.Version).IsEqualTo(atomic ? 1L : (long)SourceRows);
        await Assert.That(result.Atomic).IsEqualTo(atomic);
        await Assert.That(destination.Current.Open(Keys).Current.Rows.ContainsKey(1L)).IsTrue();
        await Assert.That(destination.Current.Open(Keys).Current.Rows.ContainsKey((long)SourceRows)).IsTrue();
    }

    /// <summary>Failures after conversion starts never publish an atomic transaction.</summary>
    /// <param name="failure">Conversion, count, width or duplicate failure.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task AtomicFailures(int failure)
    {
        var source = new RelationalDatabase(static () => Source());
        var destination = new Database();
        var failed = false;
        try
        {
            await SqliteLiveMigration.ImportAsync(
                destination,
                source,
                ("main", SourceTable),
                Keys,
                row => failure switch
            {
                    0 when (long)row["id"]! == (long)SourceRows => throw new FormatException("Rejected conversion."),
                    DuplicateFailure => 1L,
                        _ => (long)row["id"]!,
                },
                new() { BatchRows = 1, ExpectedRows = failure == 1 ? 0 : SourceRows, ExpectedColumns = failure == SourceRows ? 1 : SourceColumns },
                default);
        }
        catch (Exception exception) when (exception is FormatException or InvalidDataException or InvalidOperationException)
        {
            failed = true;
        }

        await Assert.That(failed).IsTrue();
        await Assert.That(destination.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Cancellation during conversion rolls back atomic staging.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CancellationRollsBack()
    {
        using var cancellation = new CancellationTokenSource();
        var destination = new Database();
        var source = new RelationalDatabase(static () => Source());
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await SqliteLiveMigration.ImportAsync(
                destination,
                source,
                ("main", SourceTable),
                Keys,
                row =>
            {
                cancellation.Cancel();
                return (long)row["id"]!;
            },
                null,
                cancellation.Token);
        });
        await Assert.That(destination.Current.Version).IsEqualTo(0L);
    }

    /// <summary>Durable imports remain available after closing and reopening the catalog.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FileReopen()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "live.dbrx");
            var schema = new DatabaseSchema().Register(Keys, SqliteMigrationJson.Default.Int64Array);
            var source = new RelationalDatabase(static () => Source());
            await using (var destination = await DatabaseFile.OpenAsync(path, schema, default))
            {
                await SqliteLiveMigration.ImportAsync(destination, source, ("main", SourceTable), Keys, static row => (long)row["id"]!, null, default);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, schema, default);
            await Assert.That(reopened.Current.Open(Keys).Current.Rows.Count).IsEqualTo(SourceRows);
            await Assert.That(reopened.Current.Open(Keys).Current.Rows.ContainsKey((long)SourceRows)).IsTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Nonatomic failures preserve completed batches while leaving failed rows unpublished.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NonatomicFailurePreservesBatch()
    {
        var destination = new Database();
        var source = new RelationalDatabase(static () => Source());
        await Assert.That(async () => await SqliteLiveMigration.ImportAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            static row => (long)row["id"]! == SourceRows ? throw new FormatException("Rejected conversion.") : (long)row["id"]!,
            new() { Atomic = false, BatchRows = 1 },
            default)).Throws<FormatException>();
        await Assert.That(destination.Current.Version).IsEqualTo(1L);
        await Assert.That(destination.Current.Open(Keys).Current.Rows.Count).IsEqualTo(1);
        await Assert.That(destination.Current.Open(Keys).Current.Rows.ContainsKey(1L)).IsTrue();
    }

    /// <summary>Empty sources create or open the destination without publishing an insert batch.</summary>
    /// <param name="atomic">Whether the import uses one transaction.</param>
    /// <param name="append">Whether the existing destination is retained.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(false, true)]
    public async Task EmptySourcePublication(bool atomic, bool append)
    {
        var destination = new Database();
        if (append)
        {
            var initial = new RelationalDatabase(static () => Source());
            _ = await SqliteLiveMigration.ImportAsync(destination, initial, ("main", SourceTable), Keys, static row => (long)row["id"]!, null, default);
        }

        var connection = Source();
        connection.Results.Rows.Clear();
        var source = new RelationalDatabase(() => connection);
        var result = await SqliteLiveMigration.ImportAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            static row => (long)row["id"]!,
            new() { Atomic = atomic, Append = append, ExpectedRows = 0 },
            default);
        await Assert.That(result.Rows).IsEqualTo(0L);
        await Assert.That(result.Batches).IsEqualTo(0L);
        await Assert.That(result.Atomic).IsEqualTo(atomic);
        await Assert.That(destination.Current.Open(Keys).Current.Rows.Count).IsEqualTo(append ? SourceRows : 0);
    }

    /// <summary>Appending new keys preserves previous rows across both transaction modes.</summary>
    /// <param name="atomic">Whether all appended rows publish together.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task AppendPreservesExistingRows(bool atomic)
    {
        const long appendedKeyOffset = 10;
        const int totalRows = SourceRows + SourceRows;
        var destination = new Database();
        var initial = new RelationalDatabase(static () => Source());
        _ = await SqliteLiveMigration.ImportAsync(destination, initial, ("main", SourceTable), Keys, static row => (long)row["id"]!, null, default);
        var source = new RelationalDatabase(static () => Source());
        var result = await SqliteLiveMigration.ImportAsync(
            destination,
            source,
            ("main", SourceTable),
            Keys,
            static row => (long)row["id"]! + appendedKeyOffset,
            new() { Atomic = atomic, Append = true, BatchRows = 1 },
            default);
        await Assert.That(result.Rows).IsEqualTo((long)SourceRows);
        await Assert.That(result.Batches).IsEqualTo((long)SourceRows);
        await Assert.That(destination.Current.Open(Keys).Current.Rows.Count).IsEqualTo(totalRows);
        await Assert.That(destination.Current.Open(Keys).Current.Rows.ContainsKey(1L)).IsTrue();
        await Assert.That(destination.Current.Open(Keys).Current.Rows.ContainsKey(appendedKeyOffset + SourceRows)).IsTrue();
    }

    /// <summary>Creates typed SQLite-shaped rows with a nullable text column and binary payload.</summary>
    /// <returns>Recording provider connection.</returns>
    private static RecordingConnection Source()
    {
        var table = new DataTable();
        _ = table.Columns.Add("id", typeof(long));
        _ = table.Columns.Add("text", typeof(string));
        _ = table.Columns.Add("payload", typeof(byte[]));
        _ = table.Rows.Add(1L, DBNull.Value, Payload);
        _ = table.Rows.Add((long)SourceRows, string.Empty, Array.Empty<byte>());
        return new RecordingConnection { Results = table };
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies typed migration from SQLite index records.</summary>
public sealed class SqliteIndexMigrationTests
{
    /// <summary>Number of fixture records and physical columns.</summary>
    private const int RecordCount = 3;

    /// <summary>Second sensor, tick, and conversion boundary.</summary>
    private const int Second = 2;

    /// <summary>Deliberately incorrect expected record count.</summary>
    private const int WrongCount = 4;

    /// <summary>Duplicate-key failure selector.</summary>
    private const int DuplicateFailure = 3;

    /// <summary>Physical event schema keyed by sensor and tick.</summary>
    private static readonly TableDefinition<(long Sensor, long Tick), (long Sensor, long Tick, string Value)> Events =
        new("events", static row => (row.Sensor, row.Tick));

    /// <summary>Both publication modes preserve physical values and acknowledge their commit count.</summary>
    /// <param name="atomic">Whether publication shares one transaction.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ImportsPhysicalRecords(bool atomic)
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        var result = await SqliteMigration.ImportWithoutRowIdAsync(
            database,
            source,
            "events",
            Events,
            static row => ((long)row[0]!, (long)row[1]!, (string)row[2]!),
            new() { Atomic = atomic, BatchRows = 1, ExpectedRows = RecordCount, ExpectedColumns = RecordCount },
            CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo((long)RecordCount);
        await Assert.That(result.Batches).IsEqualTo((long)RecordCount);
        await Assert.That(result.Atomic).IsEqualTo(atomic);
        await Assert.That(result.Version).IsEqualTo(atomic ? 1L : RecordCount);
        var rows = database.Current.Open(Events).Current.Rows;
        await Assert.That(rows.Count).IsEqualTo(RecordCount);
        await Assert.That(rows[(1, Second)].Value).IsEqualTo("v2");
        await Assert.That(rows[(1, 1)].Value).IsEqualTo("v1");
        await Assert.That(rows[(Second, 1)].Value).IsEqualTo("v1");
    }

    /// <summary>Atomic conversion and validation failures never publish a destination table.</summary>
    /// <param name="failure">Conversion, count, width, or duplicate-key failure.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(Second)]
    [Arguments(DuplicateFailure)]
    public async Task AtomicFailuresRollBack(int failure)
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        var converted = 0;
        var failed = false;
        try
        {
            _ = await SqliteMigration.ImportWithoutRowIdAsync(
                database,
            source,
            "events",
            Events,
                row =>
                {
                    converted++;
                    if (failure == 0 && converted == Second)
                    {
                        throw new FormatException("Unsupported event.");
                    }

                    return failure == DuplicateFailure ? (0L, 0L, (string)row[2]!) : ((long)row[0]!, (long)row[1]!, (string)row[2]!);
                },
                new() { BatchRows = 1, ExpectedRows = failure == 1 ? WrongCount : RecordCount, ExpectedColumns = failure == Second ? Second : RecordCount },
                CancellationToken.None);
        }
        catch (Exception exception) when (exception is FormatException or InvalidDataException or InvalidOperationException)
        {
            failed = true;
        }

        await Assert.That(failed).IsTrue();
        await Assert.That(database.Current.Version).IsEqualTo(0L);
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
        {
            _ = database.Current.Open(Events);
            return Task.CompletedTask;
        });
    }
}

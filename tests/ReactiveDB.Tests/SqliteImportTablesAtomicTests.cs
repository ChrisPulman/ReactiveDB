// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks atomic publication and validation for SQLite table imports.</summary>
public sealed class SqliteImportTablesAtomicTests
{
    /// <summary>First table in the source fixture.</summary>
    private const string Readings = "readings";

    /// <summary>Second table in the source fixture.</summary>
    private const string Events = "events";

    /// <summary>Existing destination value.</summary>
    private const int ExistingValue = 42;

    /// <summary>A destination collision after an earlier table leaves the original snapshot intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LaterCollisionRollsBackAllTables()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE events (id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO events VALUES (42)", CancellationToken.None);
        var before = database.Current;

        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(database, source, [Readings, Events], 1, CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        await Assert.That(database.Current.Names).DoesNotContain(Readings);
        var existing = await database.Current.QuerySql("SELECT id FROM events", CancellationToken.None).SingleAsync();
        await Assert.That(existing["id"]).IsEqualTo(ExistingValue);
    }

    /// <summary>Cancellation during a source read prevents publication of any table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationBeforePublication()
    {
        using var cancellation = new CancellationTokenSource();
        await using var stream = new CancelOnReadStream(SqliteGeneratedFixtures.Small(), cancellation);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        var before = database.Current;
        stream.Armed = true;

        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(database, source, [Readings, Events], 1, cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(stream.CancelledRead).IsTrue();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        await Assert.That(database.Current.Names).DoesNotContain(Readings);
        await Assert.That(database.Current.Names).DoesNotContain(Events);
    }

    /// <summary>Cancellation during the second pass releases the source reader.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelDuringLoad()
    {
        using var cancellation = new CancellationTokenSource();
        await using var stream = new CancelOnReadStream(SqliteGeneratedFixtures.Small(), cancellation);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var entry = await source.ReadSchemaAsync(CancellationToken.None).FirstAsync(static row => row.Name == Readings);
        var info = SqliteLogicalRow.Describe(entry);
        stream.Armed = true;
        var rows = source.ReadImportRowsAsync(entry.RootPage, info, SqliteGeneratedPlan.Bind(info), cancellation.Token);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OperationCanceledException>();
        stream.Armed = false;
        var restored = await source.ReadNamedRowsAsync(Readings, CancellationToken.None).FirstAsync();
        await Assert.That(restored.Count).IsEqualTo(info.Columns.Count);
    }

    /// <summary>Rejects missing arguments and nonpositive batch sizes without changing the destination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidatesArguments()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        var before = database.Current;
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync((Database)null!, source, [Readings], 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(database, null!, [Readings], 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(database, source, null!, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(database, source, [Readings], 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await SqliteMigration.ImportTablesAsync(database, source, [Readings], -1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
    }

    /// <summary>A seekable fixture stream that cancels a read after snapshot initialization.</summary>
    /// <param name="bytes">SQLite image.</param>
    /// <param name="cancellation">Operation cancellation source.</param>
    private sealed class CancelOnReadStream(byte[] bytes, CancellationTokenSource cancellation) : MemoryStream(bytes)
    {
        /// <summary>Gets or sets whether the next read cancels.</summary>
        internal bool Armed { get; set; }

        /// <summary>Gets whether cancellation was triggered by a read.</summary>
        internal bool CancelledRead { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Armed)
            {
                CancelledRead = true;
                await cancellation.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return await base.ReadAsync(buffer, cancellationToken);
        }
    }
}

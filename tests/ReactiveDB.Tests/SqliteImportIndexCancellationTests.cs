// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and invalid index references in detached SQLite index builds.</summary>
public sealed class SqliteImportIndexCancellationTests
{
    /// <summary>Source table that owns supported explicit indexes.</summary>
    private const string Items = "items";

    /// <summary>Cancellation before a scan does not dispose the caller's snapshot or its stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledScanLeavesSourceUsable()
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await SqliteMigration.InspectIndexesAsync(source, [], cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
        var entries = await source.ReadSchemaAsync(CancellationToken.None).ToArrayAsync();
        await Assert.That(entries.Length).IsGreaterThan(0);
    }

    /// <summary>Cancellation during catalog IO releases the reader for a subsequent scan.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationDuringReadReleasesSource()
    {
        await using var fixture = SqliteImportedIndexTests.Fixture();
        using var cancellation = new CancellationTokenSource();
        await using var stream = new CancelOnReadStream(fixture.ToArray(), cancellation);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        stream.Armed = true;
        await Assert.That(async () => await SqliteMigration.InspectIndexesAsync(source, [], cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(stream.CancelledRead).IsTrue();
        stream.Armed = false;
        var entries = await source.ReadSchemaAsync(CancellationToken.None).ToArrayAsync();
        await Assert.That(entries.Length).IsGreaterThan(0);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A referenced column missing from the detached table fails without retaining the source cursor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingIndexColumnFailsAndReleasesSource()
    {
        await using var stream = SqliteImportedIndexTests.Fixture();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var entry = await source.ReadSchemaAsync(CancellationToken.None).FirstAsync(static item => item.Name == Items);
        var detached = new SqlTable("id INTEGER");
        var (_, _, indexes) = await SqliteImportIndexes.PlanAsync(source, [Items], SqliteIndexImportMode.Supported, CancellationToken.None);
        await Assert.That(() => SqliteImportIndexes.Apply(indexes, new() { [entry.Name] = detached }, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(detached.HasIndexes).IsFalse();
        await Assert.That(stream.CanRead).IsTrue();
        var entries = await source.ReadSchemaAsync(CancellationToken.None).ToArrayAsync();
        await Assert.That(entries.Length).IsGreaterThan(0);
    }

    /// <summary>Seekable fixture stream that cancels an armed read.</summary>
    /// <param name="bytes">Snapshot bytes.</param>
    /// <param name="cancellation">Cancellation source.</param>
    private sealed class CancelOnReadStream(byte[] bytes, CancellationTokenSource cancellation) : MemoryStream(bytes)
    {
        /// <summary>Gets or sets whether a read should cancel.</summary>
        internal bool Armed { get; set; }

        /// <summary>Gets whether an armed read was reached.</summary>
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

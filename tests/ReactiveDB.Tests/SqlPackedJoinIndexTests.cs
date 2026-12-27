// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the clustered join file, its bounded block markers and its failure paths.</summary>
public sealed class SqlPackedJoinIndexTests
{
    /// <summary>Budget with small blocks and few markers.</summary>
    private const int Budget = 65_536;

    /// <summary>More rows than the markers can address individually.</summary>
    private const int Rows = 4_000;

    /// <summary>Distance between stored hashes, which leaves gaps for misses.</summary>
    private const int Gap = 2;

    /// <summary>Setting named by every memory failure.</summary>
    private const string Setting = "query_memory_bytes";

    /// <summary>Consecutive rows that share a hash, so that runs cross block boundaries.</summary>
    private const int RunLength = 3;

    /// <summary>Finds every run after the marker table has been thinned and preserves its order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ThinnedMarkersFindEveryRun()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using (var index = new SqlPackedJoinIndex(account))
        {
            for (var row = 0; row < Rows; row++)
            {
                index.Append(row / RunLength * Gap, new(row, [], "payload"), CancellationToken.None);
            }

            index.Seal(CancellationToken.None);
            for (var run = 0; run < Rows / RunLength; run++)
            {
                await Assert.That(Consecutive(index.Find(run * Gap, CancellationToken.None), run * RunLength)).IsEqualTo(RunLength);
            }

            await Assert.That(index.Find(1, CancellationToken.None)).IsEmpty();
            await Assert.That(index.Find(-1, CancellationToken.None)).IsEmpty();
            await Assert.That(index.Find(long.MaxValue, CancellationToken.None)).IsEmpty();
            await Assert.That(Consecutive(index.Read(CancellationToken.None), 0)).IsEqualTo(Rows);
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>An index without rows creates no file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyIndexOwnsNoFile()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using (var index = new SqlPackedJoinIndex(account))
        {
            index.Seal(CancellationToken.None);
            await Assert.That(index.Find(0, CancellationToken.None)).IsEmpty();
            await Assert.That(index.Read(CancellationToken.None)).IsEmpty();
            await Assert.That(account.SpillBytesWritten).IsEqualTo(0L);
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>A row wider than the usual block receives its own block when the budget allows it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideRowsUseTheirOwnBlock()
    {
        const int budget = 1 << 26;
        const int width = 20_000;
        using var account = new SqlQueryResources(budget, long.MaxValue);
        using (var index = new SqlPackedJoinIndex(account))
        {
            var text = new string('w', width);
            index.Append(1, new(0, [], "small"), CancellationToken.None);
            index.Append(1, new(1, [], text), CancellationToken.None);
            index.Append(Gap, new(Gap, [], "small"), CancellationToken.None);
            index.Seal(CancellationToken.None);
            SqlSortEntry[] found = [.. index.Find(1, CancellationToken.None)];
            await Assert.That(found.Length).IsEqualTo(Gap);
            await Assert.That(found[1].Payload).IsEqualTo(text);
            await Assert.That(Consecutive(index.Find(Gap, CancellationToken.None), Gap)).IsEqualTo(1);
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>A row beyond the block limit fails without exceeding the account.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OversizedRowReportsTheMemoryLimit()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using (var index = new SqlPackedJoinIndex(account))
        {
            var error = await Assert.That(() => index.Append(0, new(0, [], new string('x', Budget)), CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains(Setting);
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>Writer and reader workspaces are reserved before use.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExhaustedAccountRejectsWriterAndReader()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        await Assert.That(account.TryReserve(Budget)).IsTrue();
        using (var index = new SqlPackedJoinIndex(account))
        {
            var writer = await Assert.That(() => index.Append(0, new(0, [], null), CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(writer!.Message).Contains(Setting);
            account.Release(Budget);
            index.Append(0, new(0, [], null), CancellationToken.None);
            index.Seal(CancellationToken.None);
            var blocked = Budget - account.MemoryReservedBytes;
            await Assert.That(account.TryReserve(blocked)).IsTrue();
            var reader = await Assert.That(() => Consecutive(index.Find(0, CancellationToken.None), 0)).Throws<InvalidOperationException>();
            await Assert.That(reader!.Message).Contains(Setting);
            account.Release(blocked);
            await Assert.That(Consecutive(index.Find(0, CancellationToken.None), 0)).IsEqualTo(1);
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>Cancellation stops a write and a lookup, and later lookups succeed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationStopsWritesAndLookups()
    {
        using var account = new SqlQueryResources(Budget, long.MaxValue);
        using (var index = new SqlPackedJoinIndex(account))
        {
            using var source = new CancellationTokenSource();
            index.Append(0, new(0, [], null), source.Token);
            index.Seal(source.Token);
            await source.CancelAsync();
            await Assert.That(() => index.Append(1, new(1, [], null), source.Token)).Throws<OperationCanceledException>();
            await Assert.That(() => Consecutive(index.Find(0, source.Token), 0)).Throws<OperationCanceledException>();
            await Assert.That(Consecutive(index.Find(0, CancellationToken.None), 0)).IsEqualTo(1);
        }

        await SqlSpillFixture.ReleasedAsync(account);
    }

    /// <summary>Counts entries whose positions continue from a start.</summary>
    /// <param name="entries">Entries.</param>
    /// <param name="start">First position.</param>
    /// <returns>Entry count, or minus one when a position is out of order.</returns>
    private static int Consecutive(IEnumerable<SqlSortEntry> entries, int start)
    {
        var count = 0;
        foreach (var entry in entries)
        {
            if (entry.Position != start + count)
            {
                return -1;
            }

            count++;
        }

        return count;
    }
}

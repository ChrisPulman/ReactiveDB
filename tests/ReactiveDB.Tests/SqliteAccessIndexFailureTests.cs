// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks secondary index lookup argument and lifetime failures.</summary>
public sealed class SqliteAccessIndexFailureTests
{
    /// <summary>Rejects invalid names synchronously before enumeration.</summary>
    /// <param name="name">Invalid requested name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" \t")]
    public async Task RejectsInvalidName(string? name)
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(() => snapshot.ReadIndexAsync(name!, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Rejects missing indexes and table names during enumeration.</summary>
    /// <param name="name">Name which does not resolve to an index.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("missing")]
    [Arguments("events")]
    public async Task RejectsNonIndexName(string name)
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Drain(snapshot.ReadIndexAsync(name, CancellationToken.None))).Throws<ArgumentException>();
    }

    /// <summary>Cancellation takes precedence over an unresolved name.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsCancelledEnumeration()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await Drain(snapshot.ReadIndexAsync("missing", cancellation.Token))).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects enumeration after snapshot disposal.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsDisposedSnapshot()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = snapshot.ReadIndexAsync("missing", CancellationToken.None);
        await snapshot.DisposeAsync();
        await Assert.That(async () => await Drain(rows)).Throws<ObjectDisposedException>();
    }

    /// <summary>Enumerates the deferred lookup.</summary>
    /// <param name="rows">Physical rows.</param>
    /// <returns>Completion.</returns>
    private static async Task Drain(IAsyncEnumerable<IReadOnlyList<object?>> rows)
    {
        await foreach (var row in rows)
        {
            _ = row;
        }
    }
}

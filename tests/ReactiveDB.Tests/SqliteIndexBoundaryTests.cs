// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks boundary conditions for WITHOUT ROWID snapshot reads.</summary>
public sealed class SqliteIndexBoundaryTests
{
    /// <summary>Fixture table.</summary>
    private const string TableName = "events";

    /// <summary>Rejects missing and invalid table names and ordinary rowid tables.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TableValidation()
    {
        await using var stream = new MemoryStream(SqliteFixtureData.Utf8());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(snapshot.ReadWithoutRowIdAsync(null!, CancellationToken.None))).Throws<ArgumentNullException>();
        await Assert.That(async () => await Collect(snapshot.ReadWithoutRowIdAsync(" ", CancellationToken.None))).Throws<ArgumentException>();
        await Assert.That(async () => await Collect(snapshot.ReadWithoutRowIdAsync("missing", CancellationToken.None))).Throws<ArgumentException>();
        await Assert.That(async () => await Collect(snapshot.ReadWithoutRowIdAsync("sample", CancellationToken.None))).Throws<NotSupportedException>();
    }

    /// <summary>Observes cancellation both before and during enumeration.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Cancellation()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await Assert.That(async () => await Collect(snapshot.ReadWithoutRowIdAsync(TableName, new(true)))).Throws<OperationCanceledException>();

        using var cancellation = new CancellationTokenSource();
        await using var rows = snapshot.ReadWithoutRowIdAsync(TableName, cancellation.Token).GetAsyncEnumerator();
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Releases an iterator stopped early and rejects reads after snapshot disposal.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Disposal()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await using (var rows = snapshot.ReadWithoutRowIdAsync(TableName, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
        }

        const int expectedCount = 3;
        await Assert.That((await Collect(snapshot.ReadWithoutRowIdAsync(TableName, CancellationToken.None))).Count).IsEqualTo(expectedCount);
        await snapshot.DisposeAsync();
        await Assert.That(async () => await Collect(snapshot.ReadWithoutRowIdAsync(TableName, CancellationToken.None))).Throws<ObjectDisposedException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Materializes an async stream for assertions.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="source">Source enumeration.</param>
    /// <returns>Collected elements.</returns>
    private static async Task<List<T>> Collect<T>(IAsyncEnumerable<T> source)
    {
        var result = new List<T>();
        await foreach (var item in source)
        {
            result.Add(item);
        }

        return result;
    }
}

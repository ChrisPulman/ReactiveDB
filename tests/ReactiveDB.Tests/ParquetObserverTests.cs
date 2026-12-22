// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row group observation, failures and independent enumerations.</summary>
public sealed class ParquetObserverTests
{
    /// <summary>Unfiltered query visiting every group.</summary>
    private const string Query = "SELECT x FROM read_parquet('input')";

    /// <summary>Expected row group count.</summary>
    private const int GroupCount = 2;

    /// <summary>Observer failures propagate unchanged without closing the caller stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CallbackExceptionPropagates()
    {
        await using var stream = ParquetPruningTests.Fixture();
        var failure = new InvalidOperationException("observer failure");
        var options = new ParquetScanOptions { RowGroupVisited = (_, _) => throw failure };
        var error = await Assert.That(async () => await stream.QueryParquetAsync(Query, null, options, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(ReferenceEquals(error, failure)).IsTrue();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Cancellation requested by the observer stops the active scan.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CallbackCancellationPropagates()
    {
        await using var stream = ParquetPruningTests.Fixture();
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        Action<int, bool> observe = (_, _) =>
        {
            calls++;
            cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
        };
        var options = new ParquetScanOptions { RowGroupVisited = observe };
        await Assert.That(async () => await stream.QueryParquetAsync(Query, null, options, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>No-filter scans report each group as read and restart observations on reenumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NoFilterVisitsRestartPerEnumeration()
    {
        await using var stream = ParquetPruningTests.Fixture();
        var visits = new List<(int Index, bool Skipped)>();
        var options = new ParquetScanOptions { RowGroupVisited = (index, skipped) => visits.Add((index, skipped)) };
        var query = stream.QueryParquetAsync(Query, null, options, CancellationToken.None);
        var first = await query.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(GroupCount);
        await Assert.That(visits.Count).IsEqualTo(GroupCount);
        await Assert.That(visits[0]).IsEqualTo((0, false));
        await Assert.That(visits[1]).IsEqualTo((1, false));
        visits.Clear();
        var second = await query.ToArrayAsync();
        await Assert.That(second.Length).IsEqualTo(first.Length);
        await Assert.That(visits.Count).IsEqualTo(GroupCount);
        await Assert.That(visits[0]).IsEqualTo((0, false));
        await Assert.That(visits[1]).IsEqualTo((1, false));
    }

    /// <summary>Null scan options are rejected with a named argument error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullOptionsAreRejected()
    {
        await using var stream = ParquetPruningTests.Fixture();
        await Assert.That(async () => await stream.QueryParquetAsync(Query, null, null!, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
    }
}

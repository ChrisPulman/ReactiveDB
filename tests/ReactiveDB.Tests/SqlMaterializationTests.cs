// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Exercises the lifetime and streaming behavior of common table expressions.</summary>
public sealed class SqlMaterializationTests
{
    /// <summary>The projected column name.</summary>
    private const string Id = "id";

    /// <summary>The second input value.</summary>
    private const int Two = 2;

    /// <summary>Bindings for the source rows.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>> { [Id] = static value => value };

    /// <summary>Shares a CTE within each enumeration but rebuilds it for the next enumeration.</summary>
    /// <param name="materialization">The optional materialization hint.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("")]
    [Arguments("MATERIALIZED ")]
    public async Task SharedWithinEnumeration(string materialization)
    {
        var source = new CountingSource();
        var query = source.Rows().QuerySql($"WITH t AS {materialization}(SELECT id FROM input) SELECT id FROM t UNION ALL SELECT id FROM t", Columns);
        await Assert.That(source.Scans).IsEqualTo(0);
        await Assert.That(await ReadValues(query)).IsEqualTo("1,2,1,2");
        await Assert.That(source.Scans).IsEqualTo(1);
        await Assert.That(source.Yields).IsEqualTo(Two);
        await Assert.That(await ReadValues(query)).IsEqualTo("1,2,1,2");
        await Assert.That(source.Scans).IsEqualTo(Two);
        const int four = 4;
        await Assert.That(source.Yields).IsEqualTo(four);
    }

    /// <summary>Stops a singly referenced non-materialized CTE as soon as the limit is satisfied.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NotMaterializedStreamsLimit()
    {
        var source = new CountingSource();
        const string sql = "WITH t AS NOT MATERIALIZED (SELECT id FROM input) SELECT id FROM t LIMIT 1";
        var query = source.Rows().QuerySql(sql, Columns);
        await Assert.That(await ReadValues(query)).IsEqualTo("1");
        await Assert.That(source.Scans).IsEqualTo(1);
        await Assert.That(source.Yields).IsEqualTo(1);
    }

    /// <summary>Propagates consumer cancellation while the CTE is being materialized.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancellationDuringMaterialization()
    {
        using var cancellation = new CancellationTokenSource();
        var source = new CountingSource(cancellation);
        const string sql = "WITH t AS MATERIALIZED (SELECT id FROM input) SELECT id FROM t UNION ALL SELECT id FROM t";
        var query = source.Rows().QuerySql(sql, Columns);
        await using var cursor = query.GetAsyncEnumerator(cancellation.Token);
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(source.Scans).IsEqualTo(1);
        await Assert.That(source.Yields).IsEqualTo(1);
    }

    /// <summary>Independent readers can interleave and cancel without sharing materialized rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IndependentConsumers()
    {
        using var request = new CancellationTokenSource();
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var source = new CountingSource();
        const string sql = "WITH t AS (SELECT id FROM input) SELECT id FROM t";
        var query = source.Rows().QuerySql(sql, Columns, request.Token);
        await using var left = query.GetAsyncEnumerator(first.Token);
        await using var right = query.GetAsyncEnumerator(second.Token);
        await Assert.That(await left.MoveNextAsync()).IsTrue();
        await Assert.That(await right.MoveNextAsync()).IsTrue();
        await first.CancelAsync();
        await Assert.That(async () => await left.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(await right.MoveNextAsync()).IsTrue();
        await Assert.That(right.Current[Id]).IsEqualTo(Two);
        await Assert.That(await right.MoveNextAsync()).IsFalse();
        await Assert.That(source.Scans).IsEqualTo(Two);
    }

    /// <summary>Reads the projected values in sequence.</summary>
    /// <param name="rows">The result rows.</param>
    /// <returns>The comma-separated values.</returns>
    private static async Task<string> ReadValues(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows)
    {
        var values = new List<object?>();
        await foreach (var row in rows)
        {
            values.Add(row[Id]);
        }

        return string.Join(",", values);
    }

    /// <summary>Tracks scans and rows emitted by a reusable asynchronous source.</summary>
    /// <param name="cancelAfterFirst">An optional cancellation source triggered after the first row.</param>
    private sealed class CountingSource(CancellationTokenSource? cancelAfterFirst = null)
    {
        /// <summary>Gets the number of scans started.</summary>
        public int Scans { get; private set; }

        /// <summary>Gets the number of source rows emitted.</summary>
        public int Yields { get; private set; }

        /// <summary>Enumerates the source rows.</summary>
        /// <param name="cancellationToken">The consumer cancellation token.</param>
        /// <returns>The source rows.</returns>
        public async IAsyncEnumerable<int> Rows([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Scans++;
            cancellationToken.ThrowIfCancellationRequested();
            Yields++;
            yield return 1;
            if (cancelAfterFirst is not null)
            {
                await cancelAfterFirst.CancelAsync();
            }

            cancellationToken.ThrowIfCancellationRequested();
            Yields++;
            yield return Two;
        }
    }
}

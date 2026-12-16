// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Tests positional joins and their streaming behavior.</summary>
public sealed class SqlPositionalJoinTests
{
    /// <summary>Left output label.</summary>
    private const string LeftId = "left_id";

    /// <summary>Right output label.</summary>
    private const string RightId = "right_id";

    /// <summary>Column bindings for the streaming input.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>> { ["id"] = static value => value };

    /// <summary>Pairs rows in source order and pads the shorter side.</summary>
    /// <param name="leftCount">Number of left rows.</param>
    /// <param name="rightCount">Number of right rows.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(3, 2)]
    [Arguments(2, 3)]
    [Arguments(2, 2)]
    [Arguments(0, 2)]
    [Arguments(2, 0)]
    [Arguments(0, 0)]
    public async Task PairsAndPadsGeneratedRows(int leftCount, int rightCount)
    {
        var sql = $"SELECT a.id AS left_id, b.id AS right_id FROM range({leftCount}) a(id) POSITIONAL JOIN range({rightCount}) b(id)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Math.Max(leftCount, rightCount));
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][LeftId]).IsEqualTo(index < leftCount ? (long?)index : null);
            await Assert.That(rows[index][RightId]).IsEqualTo(index < rightCount ? (long?)index : null);
        }
    }

    /// <summary>Pairs derived rows by position even when values do not match.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DerivedSourcesPreserveTheirSequence()
    {
        const string sql = "SELECT a.x AS left_id, b.y AS right_id"
            + " FROM (SELECT x FROM (VALUES (3), (1), (2)) t(x)) a"
            + " POSITIONAL JOIN (SELECT y FROM (VALUES (8), (9)) t(y)) b";
        int?[] left = [3, 1, 2];
        int?[] right = [8, 9, null];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(left.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][LeftId]).IsEqualTo(left[index]);
            await Assert.That(rows[index][RightId]).IsEqualTo(right[index]);
        }
    }

    /// <summary>Feeds padded rows into a subsequent positional join.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ChainedJoinsPadEachInput()
    {
        const string sql = "SELECT a.x, b.y, c.z FROM range(1) a(x)"
            + " POSITIONAL JOIN range(2) b(y) POSITIONAL JOIN range(3) c(z)";
        long?[] left = [0, null, null];
        long?[] middle = [0, 1, null];
        long?[] right = [0, 1, 2];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(right.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["x"]).IsEqualTo(left[index]);
            await Assert.That(rows[index]["y"]).IsEqualTo(middle[index]);
            await Assert.That(rows[index]["z"]).IsEqualTo(right[index]);
        }
    }

    /// <summary>Rejects predicates on positional joins.</summary>
    /// <param name="clause">The invalid predicate clause.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("ON a.id = b.id")]
    [Arguments("USING (id)")]
    public async Task RejectsJoinConditions(string clause)
    {
        var sql = $"SELECT * FROM range(2) a(id) POSITIONAL JOIN range(2) b(id) {clause}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Stops reading the source when the first result satisfies the limit.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LimitStreamsInput()
    {
        var source = new CountingSource();
        const string sql = "SELECT a.id AS left_id, b.id AS right_id FROM input a POSITIONAL JOIN range(100) b(id) LIMIT 1";
        var rows = await source.Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][LeftId]).IsEqualTo(1);
        await Assert.That(rows[0][RightId]).IsEqualTo(0L);
        await Assert.That(source.Yields).IsEqualTo(1);
    }

    /// <summary>Propagates cancellation between positional pairs.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancellationStopsEnumeration()
    {
        using var cancellation = new CancellationTokenSource();
        const string sql = "SELECT a.id FROM range(3) a(id) POSITIONAL JOIN range(3) b(id)";
        await using var cursor = new Database().Current.QuerySql(sql, CancellationToken.None).GetAsyncEnumerator(cancellation.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Tracks rows requested from a streaming input.</summary>
    private sealed class CountingSource
    {
        /// <summary>Gets the number of emitted rows.</summary>
        public int Yields { get; private set; }

        /// <summary>Enumerates source rows.</summary>
        /// <param name="cancellationToken">The consumer cancellation token.</param>
        /// <returns>The asynchronous input.</returns>
        public async IAsyncEnumerable<int> Rows([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            const int count = 3;
            for (var value = 1; value <= count; value++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Yields++;
                yield return value;
                await Task.Yield();
            }
        }
    }
}

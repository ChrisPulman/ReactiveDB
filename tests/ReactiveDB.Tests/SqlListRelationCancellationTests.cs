// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation during list relation streaming.</summary>
public sealed class SqlListRelationCancellationTests
{
    /// <summary>Query with elements remaining after its first row.</summary>
    private const string Sql = "SELECT * FROM unnest([1,2,3]) WITH ORDINALITY AS u(v,n)";

    /// <summary>Disposes a partial enumeration with separately supplied query and reader tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyStopWithLinkedTokens()
    {
        using var query = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var source = new SqlResult(["v"], Values());
        var result = SqlSourceOrdinality.Append(source, query.Token);
        await using var cursor = result.Rows.GetAsyncEnumerator(reader.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["ordinality"]).IsEqualTo((object)1L);
    }

    /// <summary>Propagates a source failure after a valid output row and disposes the enumerator.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SourceFailure()
    {
        var source = new SqlResult(["v"], Values());
        var result = SqlSourceOrdinality.Append(source, CancellationToken.None);
        await using var cursor = result.Rows.GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Verifies both query and enumeration cancellation interrupt a list relation.</summary>
    /// <param name="cancelQuery">Whether to cancel the outer query token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CancelDuringRead(bool cancelQuery)
    {
        using var query = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var rows = new Database().Current.QuerySql(Sql, query.Token);
        await using var cursor = rows.GetAsyncEnumerator(reader.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["v"]).IsEqualTo((object)1);
        await Assert.That(cursor.Current["n"]).IsEqualTo((object)1L);
        await (cancelQuery ? query : reader).CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Provides a first row before a source failure.</summary>
    /// <returns>One row.</returns>
    /// <exception cref="InvalidOperationException">Reading beyond the first row fails.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Values()
    {
        await Task.Yield();
        yield return new Dictionary<string, object?> { ["v"] = 1 };
        throw new InvalidOperationException("Source closed.");
    }
}

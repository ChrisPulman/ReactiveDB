// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks FROM-first queries over mapped asynchronous rows.</summary>
public sealed class FromFirstStreamTests
{
    /// <summary>Expected pair size.</summary>
    private const int Two = 2;

    /// <summary>Third stream identifier.</summary>
    private const int Three = 3;

    /// <summary>Label output key.</summary>
    private const string LabelKey = "label";

    /// <summary>Maps source values to query columns.</summary>
    private static readonly IReadOnlyDictionary<string, Func<(int Id, string Label), object?>> Columns =
        new Dictionary<string, Func<(int Id, string Label), object?>> { ["id"] = static row => row.Id, [LabelKey] = static row => row.Label };

    /// <summary>Applies the filter and projection to a mapped stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionAndFilter()
    {
        (int Id, string Label)[] input = [(1, "one"), (Two, "two"), (Three, "three")];
        var rows = await input.ToAsyncEnumerable().QuerySql("FROM rows SELECT label WHERE id > 1", Columns, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0][LabelKey]).IsEqualTo("two");
        await Assert.That(rows[1][LabelKey]).IsEqualTo("three");
    }

    /// <summary>Expands mapped columns when SELECT is omitted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ImplicitProjection()
    {
        (int Id, string Label)[] input = [(1, "one"), (Two, "two")];
        var row = await input.ToAsyncEnumerable().QuerySql("FROM rows WHERE id = 2", Columns, CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(Two);
        await Assert.That(row["id"]).IsEqualTo(Two);
        await Assert.That(row[LabelKey]).IsEqualTo("two");
    }

    /// <summary>Preserves keyword text and escaped quotes inside literals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeywordLiterals()
    {
        (int Id, string Label)[] input = [(1, "it's SELECT FROM WHERE"), (Two, "other")];
        const string sql = "FROM rows SELECT label, 'WHERE SELECT FROM' AS text WHERE label = 'it''s SELECT FROM WHERE'";
        var row = await input.ToAsyncEnumerable().QuerySql(sql, Columns, CancellationToken.None).SingleAsync();
        await Assert.That(row[LabelKey]).IsEqualTo("it's SELECT FROM WHERE");
        await Assert.That(row["text"]).IsEqualTo("WHERE SELECT FROM");
    }

    /// <summary>Propagates a cancelled query token during enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cancellation()
    {
        (int Id, string Label)[] input = [(1, "one")];
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var query = input.ToAsyncEnumerable().QuerySql("FROM rows SELECT label WHERE id > 0", Columns, cancellation.Token);
        await Assert.That(async () => await query.ToArrayAsync()).Throws<OperationCanceledException>();
    }
}

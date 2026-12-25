// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks statement-local full-text scores and failed query recovery.</summary>
public sealed class SqlFtsSearchTests
{
    /// <summary>Second document key.</summary>
    private const int SecondKey = 2;

    /// <summary>Missing document key.</summary>
    private const int MissingKey = 99;

    /// <summary>First indexed search term.</summary>
    private const string FirstTerm = "apple";

    /// <summary>Second indexed search term.</summary>
    private const string SecondTerm = "banana";

    /// <summary>Repeated lookups retain scores and changed queries replace cached matches.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Match_RefreshesScoresWhenQueryChanges()
    {
        var search = new SqlFtsSearch(await IndexedTable());
        var score = search.Match(1, FirstTerm, CancellationToken.None);
        await Assert.That(score.HasValue).IsTrue();
        await Assert.That(score.GetValueOrDefault()).IsGreaterThan(0D);
        await Assert.That(search.Match(1, FirstTerm, CancellationToken.None)).IsEqualTo(score);
        await Assert.That(search.Match(SecondKey, FirstTerm, CancellationToken.None)).IsNull();
        await Assert.That(search.Match(SecondKey, SecondTerm, CancellationToken.None).HasValue).IsTrue();
        await Assert.That(search.Match(1, SecondTerm, CancellationToken.None)).IsNull();
        await Assert.That(search.Match(1, FirstTerm, CancellationToken.None)).IsEqualTo(score);
        await Assert.That(search.Match(MissingKey, FirstTerm, CancellationToken.None)).IsNull();
    }

    /// <summary>Null inputs short circuit even without an index.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Match_NullInputsReturnNull()
    {
        var search = new SqlFtsSearch(new SqlTable("id INTEGER, body TEXT"));
        await Assert.That(search.Match(null, FirstTerm, CancellationToken.None)).IsNull();
        await Assert.That(search.Match(1, null, CancellationToken.None)).IsNull();
        await Assert.That(search.Match(null, SecondKey, CancellationToken.None)).IsNull();
    }

    /// <summary>Cancellation takes precedence over null inputs and cached scores.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Match_CancellationChecksCachedAndNullInputs()
    {
        var search = new SqlFtsSearch(await IndexedTable());
        _ = search.Match(1, FirstTerm, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => search.Match(1, FirstTerm, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => search.Match(null, null, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Failed query parsing leaves the previous successful cache usable.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Match_InvalidQueriesDoNotPoisonCache()
    {
        var search = new SqlFtsSearch(await IndexedTable());
        var score = search.Match(1, FirstTerm, CancellationToken.None);
        await Assert.That(() => search.Match(1, SecondKey, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(() => search.Match(1, "(", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(search.Match(1, FirstTerm, CancellationToken.None)).IsEqualTo(score);
        await Assert.That(search.Match(SecondKey, SecondTerm, CancellationToken.None).HasValue).IsTrue();
    }

    /// <summary>Concurrent scores always belong to the requested expression.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ConcurrentReaders()
    {
        const int probes = 512;
        var search = new SqlFtsSearch(await IndexedTable());
        await Parallel.ForEachAsync(Enumerable.Range(0, probes), CancellationToken.None, async (index, token) =>
        {
            var first = (index & 1) == 0;
            var term = first ? FirstTerm : SecondTerm;
            await Assert.That(search.Match(1, term, token).HasValue).IsEqualTo(first);
            await Assert.That(search.Match(SecondKey, term, token).HasValue).IsEqualTo(!first);
        });
    }

    /// <summary>Requires an index for non-null valid searches.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task Match_MissingIndexThrows()
    {
        var search = new SqlFtsSearch(new SqlTable("id INTEGER, body TEXT"));
        await Assert.That(() => search.Match(1, FirstTerm, CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Creates a deterministic two-document index.</summary>
    /// <returns>Table with its full-text declaration installed.</returns>
    private static async Task<SqlTable> IndexedTable()
    {
        var table = new SqlTable("id INTEGER PRIMARY KEY, body TEXT");
        _ = await table.Data.InsertAsync([new SqlRecord(1, [1, FirstTerm]), new SqlRecord(SecondKey, [SecondKey, SecondTerm])]);
        table.SetFullText(new("id", ["body"], 1, true, true), CancellationToken.None);
        return table;
    }
}

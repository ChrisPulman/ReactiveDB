// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL row deltas bind document keys and nullable text fields correctly.</summary>
public sealed class Bm25DeltaSqlBindingTests
{
    /// <summary>Original document key.</summary>
    private const string OldKey = "old";

    /// <summary>Original search term.</summary>
    private const string FoxTerm = "fox";

    /// <summary>Title field.</summary>
    private const string TitleColumn = "title";

    /// <summary>Body field.</summary>
    private const string BodyColumn = "body";

    /// <summary>Supported tokenizer version.</summary>
    private const int Version = 1;

    /// <summary>Missing physical row key.</summary>
    private const int MissingKey = 99;

    /// <summary>Unchanged and nonexistent keys preserve search results while nullable fields remain valid.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MissingAndUnchangedRowsRetainDocuments()
    {
        var table = new SqlTable("id VARCHAR, title VARCHAR, body VARCHAR");
        var definition = new SqlFtsDefinition("id", [TitleColumn, BodyColumn], Version, true, true);
        var index = new FullTextExpressionIndex([new(OldKey, FoxTerm)], definition.Tokenizer(), CancellationToken.None);
        var row = new SqlRecord(1, [OldKey, null, FoxTerm]);
        var rows = ImmutableDictionary<object, SqlRecord>.Empty.Add(1, row);
        var unknown = definition with { Key = "missing" };
        await Assert.That(() => unknown.Apply(index, table.Layout, rows, rows, [1], CancellationToken.None)).Throws<FormatException>();
        var changed = definition.Apply(index, table.Layout, rows, rows, [1, MissingKey], CancellationToken.None);
        await Assert.That(Keys(changed, FoxTerm)).IsEqualTo(OldKey);
        var emptyText = rows.SetItem(1, new(1, [OldKey, null, null]));
        var cleared = definition.Apply(changed, table.Layout, rows, emptyText, [1], CancellationToken.None);
        await Assert.That(Keys(cleared, FoxTerm)).IsEqualTo(string.Empty);
        await Assert.That(Keys(index, FoxTerm)).IsEqualTo(OldKey);
    }

    /// <summary>A physical row may retain its identity while changing its indexed document key.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DocumentKeyChangeRemovesOldAndAddsNewKey()
    {
        var table = new SqlTable("id VARCHAR, title VARCHAR, body VARCHAR");
        var definition = new SqlFtsDefinition("id", [TitleColumn, BodyColumn], Version, true, true);
        var index = new FullTextExpressionIndex([new(OldKey, FoxTerm)], definition.Tokenizer(), CancellationToken.None);
        var before = ImmutableDictionary<object, SqlRecord>.Empty.Add(1, new(1, [OldKey, FoxTerm, null]));
        var after = before.SetItem(1, new(1, ["new", null, "bird"]));
        var changed = definition.Apply(index, table.Layout, before, after, [1], CancellationToken.None);
        await Assert.That(Keys(changed, FoxTerm)).IsEqualTo(string.Empty);
        await Assert.That(Keys(changed, "bird")).IsEqualTo("new");
        await Assert.That(Keys(index, FoxTerm)).IsEqualTo(OldKey);
    }

    /// <summary>Cancellation is observed even when no changed row exists in either snapshot.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancelledMissingRowDeltaLeavesOriginalIndexUsable()
    {
        var table = new SqlTable("id VARCHAR, body VARCHAR");
        var definition = new SqlFtsDefinition("id", [BodyColumn], Version, true, true);
        var index = new FullTextExpressionIndex([new(OldKey, FoxTerm)], definition.Tokenizer(), CancellationToken.None);
        var rows = ImmutableDictionary<object, SqlRecord>.Empty;
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => definition.Apply(index, table.Layout, rows, rows, [MissingKey], cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(Keys(index, FoxTerm)).IsEqualTo(OldKey);
    }

    /// <summary>Renders matching document keys without relevance ordering concerns.</summary>
    /// <param name="index">Immutable expression index.</param>
    /// <param name="term">Search term.</param>
    /// <returns>Comma-separated document keys.</returns>
    private static string Keys(FullTextExpressionIndex index, string term)
    {
        var hits = index.Search(FullTextQueryParser.Parse(term, CancellationToken.None), 0, 0, CancellationToken.None);
        var keys = new object[hits.Count];
        for (var position = 0; position < hits.Count; position++)
        {
            keys[position] = hits[position].Key;
        }

        return string.Join(",", keys);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks isolation of independently derived full-text index snapshots.</summary>
public sealed class Bm25DeltaBranchTests
{
    /// <summary>Original document term.</summary>
    private const string Retained = "retained";

    /// <summary>Grandchild term.</summary>
    private const string Descendant = "descendant";

    /// <summary>Replaced document key.</summary>
    private const int First = 1;

    /// <summary>Unchanged document key.</summary>
    private const int Second = 2;

    /// <summary>Another unchanged document key.</summary>
    private const int Third = 3;

    /// <summary>Added document key.</summary>
    private const int Fourth = 4;

    /// <summary>Distinct terms assigned to the independently derived snapshots.</summary>
    private static readonly string[] BranchTerms = ["branchalpha", "branchbeta", "branchgamma", "branchdelta"];

    /// <summary>Concurrent branches keep their own postings and leave their parent unchanged.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ConcurrentBranchesKeepIndependentTermSets()
    {
        var tokenizer = new FullTextTokenizer(FullTextTokenizer.CurrentVersion, true, true, []);
        var source = new FullTextExpressionIndex(
            [new(First, "common old"), new(Second, "common retained"), new(Third, "other")],
            tokenizer,
            CancellationToken.None);

        var tasks = Array.ConvertAll(BranchTerms, term => Task.Run(() => source.Apply(
            [First],
            [new(First, $"common {term}"), new(Fourth, term)],
            CancellationToken.None)));
        var branches = await Task.WhenAll(tasks);

        await Assert.That(Keys(source, "old")).IsEqualTo("1");
        await Assert.That(Keys(source, "common")).IsEqualTo("1,2");
        await Assert.That(Keys(source, Retained)).IsEqualTo("2");
        for (var index = 0; index < branches.Length; index++)
        {
            var branch = branches[index];
            await Assert.That(Keys(branch, "old")).IsEqualTo(string.Empty);
            await Assert.That(Keys(branch, "common")).IsEqualTo("1,2");
            await Assert.That(Keys(branch, Retained)).IsEqualTo("2");
            await Assert.That(Keys(branch, BranchTerms[index])).IsEqualTo("1,4");
            await Assert.That(Keys(branch, $"\"common {BranchTerms[index]}\"")).IsEqualTo("1");
            for (var other = 0; other < BranchTerms.Length; other++)
            {
                await Assert.That(Keys(source, BranchTerms[other])).IsEqualTo(string.Empty);
                if (other != index)
                {
                    await Assert.That(Keys(branch, BranchTerms[other])).IsEqualTo(string.Empty);
                }
            }
        }

        var descendant = branches[0].Apply([Second], [new(Second, Descendant)], CancellationToken.None);
        await Assert.That(Keys(descendant, Retained)).IsEqualTo(string.Empty);
        await Assert.That(Keys(descendant, Descendant)).IsEqualTo("2");
        await Assert.That(Keys(branches[0], Retained)).IsEqualTo("2");
        await Assert.That(Keys(branches[0], Descendant)).IsEqualTo(string.Empty);
        await Assert.That(Keys(source, Retained)).IsEqualTo("2");
    }

    /// <summary>Returns matching integer keys in ascending order.</summary>
    /// <param name="index">Snapshot under test.</param>
    /// <param name="query">Full-text expression.</param>
    /// <returns>Comma-separated document keys.</returns>
    private static string Keys(FullTextExpressionIndex index, string query)
    {
        var parsed = FullTextQueryParser.Parse(query, CancellationToken.None);
        var hits = index.Search(parsed, 0, 0, CancellationToken.None);
        var keys = new List<int>();
        foreach (var hit in hits)
        {
            keys.Add((int)hit.Key);
        }

        keys.Sort();
        return string.Join(',', keys);
    }
}

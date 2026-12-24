// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks two-lane text membership against ordinary tuple equality.</summary>
public sealed class IntegerSetTextPairTests
{
    /// <summary>Text values, nulls, and positions retain their distinct identities across lane reuse.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TextPairsMatchTupleEqualityForNullsAndSwappedPositions()
    {
        const string Alpha = "alpha";
        (string? First, string? Second)[] pairs =
        [
            (null, null),
            (null, string.Empty),
            (string.Empty, null),
            (string.Empty, string.Empty),
            (Alpha, "beta"),
            ("beta", Alpha),
            (Alpha, Alpha),
            ("Alpha", "beta"),
            ("a\0b", "a"),
            ("a", "a\0b"),
            ("é", "e\u0301"),
            ("😀", "東京"),
            (null, Alpha),
            (Alpha, null),
            (null, null),
            (string.Empty, null),
            (new string(['a', 'l', 'p', 'h', 'a']), new string(['b', 'e', 't', 'a'])),
            ("beta", Alpha),
        ];

        await AssertMatchesReference(pairs);
    }

    /// <summary>Many unique, reversed, nullable, and repeated pairs agree with a reference set.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ThousandsOfTextPairsMatchReferenceSet()
    {
        const int PairCount = 4096;
        const int InsertionsPerPair = 4;
        const int FirstNullPeriod = 7;
        const int SecondNullPeriod = 11;
        var pairs = new List<(string? First, string? Second)>(PairCount * InsertionsPerPair);
        for (var i = 0; i < PairCount; i++)
        {
            var first = i % FirstNullPeriod == 0 ? null : $"first-{i}";
            var second = i % SecondNullPeriod == 0 ? null : $"second-{i}";
            pairs.Add((first, second));
            pairs.Add((second, first));
            pairs.Add((first, second));
            pairs.Add((second, first));
        }

        await AssertMatchesReference(pairs);
    }

    /// <summary>Compares each insertion result with a reference set in the same order.</summary>
    /// <param name="pairs">Pairs to insert into both sets.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertMatchesReference(IEnumerable<(string? First, string? Second)> pairs)
    {
        const int PairWidth = 2;
        var lanes = new SqlIntegerSetLanes(PairWidth);
        var reference = new HashSet<(string? First, string? Second)>();
        var mismatches = new List<(int Index, string? First, string? Second, bool Expected, bool Actual)>();
        var index = 0;
        foreach (var pair in pairs)
        {
            lanes.SetText(0, pair.First);
            lanes.SetText(1, pair.Second);
            var expected = reference.Add(pair);
            var actual = lanes.Accept();
            if (actual != expected)
            {
                mismatches.Add((index, pair.First, pair.Second, expected, actual));
            }

            index++;
        }

        await Assert.That(mismatches).IsEmpty();
    }
}

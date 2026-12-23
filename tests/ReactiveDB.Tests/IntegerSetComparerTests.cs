// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies integer set key equality and ownership.</summary>
public sealed class IntegerSetComparerTests
{
    /// <summary>First key value.</summary>
    private const long First = 10;

    /// <summary>Second key value.</summary>
    private const long Second = 20;

    /// <summary>Replacement key value.</summary>
    private const long Replacement = 30;

    /// <summary>Checks array equality, including null and empty keys.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ArrayEqualityDistinguishesNullAndContents()
    {
        var comparer = IntegerSetComparer.Instance;
        long[] key = [First, Second];
        long[] equal = [First, Second];
        long[] differentValue = [First, Replacement];
        long[] differentLength = [First];
        long[] empty = [];

        await Assert.That(comparer.Equals((long[]?)null, null)).IsTrue();
        await Assert.That(comparer.Equals((long[]?)null, empty)).IsFalse();
        await Assert.That(comparer.Equals(empty, null)).IsFalse();
        await Assert.That(comparer.Equals(key, key)).IsTrue();
        await Assert.That(comparer.Equals(key, equal)).IsTrue();
        await Assert.That(comparer.Equals(key, differentValue)).IsFalse();
        await Assert.That(comparer.Equals(key, differentLength)).IsFalse();
        await Assert.That(comparer.GetHashCode(key)).IsEqualTo(comparer.GetHashCode(equal));
    }

    /// <summary>Checks alternate span equality and hash compatibility with arrays.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SpanEqualityAndHashMatchArrayKeys()
    {
        var arrays = IntegerSetComparer.Instance;
        var spans = IntegerSetComparer.Instance;
        long[] key = [First, Second];
        long[] equal = [First, Second];
        long[] differentValue = [First, Replacement];
        long[] differentLength = [First];
        long[] empty = [];

        // Evaluate spans before awaiting so no ref struct survives an await.
        var equalKeys = spans.Equals(equal.AsSpan(), key);
        var unequalValues = spans.Equals(differentValue.AsSpan(), key);
        var unequalLengths = spans.Equals(differentLength.AsSpan(), key);
        var emptyKeys = spans.Equals(ReadOnlySpan<long>.Empty, empty);
        var emptyAndNull = spans.Equals(ReadOnlySpan<long>.Empty, null!);
        var spanHash = spans.GetHashCode(equal.AsSpan());
        var emptySpanHash = spans.GetHashCode(ReadOnlySpan<long>.Empty);

        await Assert.That(equalKeys).IsTrue();
        await Assert.That(unequalValues).IsFalse();
        await Assert.That(unequalLengths).IsFalse();
        await Assert.That(emptyKeys).IsTrue();
        await Assert.That(emptyAndNull).IsFalse();
        await Assert.That(spanHash).IsEqualTo(arrays.GetHashCode(key));
        await Assert.That(emptySpanHash).IsEqualTo(arrays.GetHashCode(empty));
    }

    /// <summary>Checks that a created key owns its values after the scratch array is reused.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CreateCopiesScratchValues()
    {
        var arrays = IntegerSetComparer.Instance;
        var spans = IntegerSetComparer.Instance;
        long[] scratch = [First, Second];
        long[] expected = [First, Second];
        var created = spans.Create(scratch.AsSpan());
        var originalHash = arrays.GetHashCode(created);
        scratch[0] = Replacement;
        scratch[1] = First;
        var reused = spans.Create(scratch.AsSpan());

        await Assert.That(ReferenceEquals(created, scratch)).IsFalse();
        await Assert.That(arrays.Equals(created, expected)).IsTrue();
        await Assert.That(arrays.Equals(created, reused)).IsFalse();
        await Assert.That(arrays.GetHashCode(created)).IsEqualTo(originalHash);
    }
}

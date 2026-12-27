// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks equality and ownership of composite grouping keys.</summary>
public sealed class SqlGroupCellTests
{
    /// <summary>Prehashing integer cells preserves the component hash for all integer widths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerPrehashPreservesComponentHashes()
    {
        var comparer = new SqlGroupCell.Comparer();
        const int offset = 17;
        long?[] numbers = [null, 0, -1, long.MinValue, long.MaxValue, long.MaxValue - offset];
        foreach (var number in numbers)
        {
            SqlGroupCell[] key = [new(number, "ordinal text")];
            var expected = default(HashCode);
            expected.Add(number.GetValueOrDefault());
            expected.Add("ordinal text", StringComparer.Ordinal);
            await Assert.That(comparer.GetHashCode(key)).IsEqualTo(expected.ToHashCode());
            await Assert.That(comparer.GetHashCode(key.AsSpan())).IsEqualTo(expected.ToHashCode());
        }
    }

    /// <summary>Equivalent arrays and spans compare equally and produce matching hashes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EqualKeysHaveEqualHashes()
    {
        var comparer = new SqlGroupCell.Comparer();
        const int number = 7;
        SqlGroupCell[] first = [new(number, null), new(null, "alpha"), new(null, null)];
        SqlGroupCell[] second = [new(number, null), new(null, "alpha"), new(null, null)];
        var ordinaryEqual = comparer.Equals(first, second);
        var alternateEqual = comparer.Equals(first.AsSpan(), second);
        var ordinaryHash = comparer.GetHashCode(first);
        var otherHash = comparer.GetHashCode(second);
        var alternateHash = comparer.GetHashCode(first.AsSpan());

        await Assert.That(ordinaryEqual).IsTrue();
        await Assert.That(alternateEqual).IsTrue();
        await Assert.That(ordinaryHash).IsEqualTo(otherHash);
        await Assert.That(alternateHash).IsEqualTo(ordinaryHash);
    }

    /// <summary>Length, ordering, case, numeric values and nulls are significant.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DifferentKeysDoNotCompareEqual()
    {
        var comparer = new SqlGroupCell.Comparer();
        const int differentNumber = 2;
        SqlGroupCell[] key = [new(1, null), new(null, "a"), new(null, null)];
        SqlGroupCell[][] different =
        [
            [new(1, null), new(null, "a")],
            [new(null, "a"), new(1, null), new(null, null)],
            [new(1, null), new(null, "A"), new(null, null)],
            [new(differentNumber, null), new(null, "a"), new(null, null)],
            [new(1, null), new(null, "a"), new(null, string.Empty)],
            [new(1, null), new(null, "a"), new(0, null)],
        ];

        foreach (var candidate in different)
        {
            var ordinaryEqual = comparer.Equals(key, candidate);
            var alternateEqual = comparer.Equals(key.AsSpan(), candidate);
            await Assert.That(ordinaryEqual).IsFalse();
            await Assert.That(alternateEqual).IsFalse();
        }
    }

    /// <summary>Null arrays differ from empty arrays, and empty spans match empty keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullArraysAndEmptyKeys()
    {
        var comparer = new SqlGroupCell.Comparer();
        SqlGroupCell[] empty = [];
        var nullHash = comparer.GetHashCode((SqlGroupCell[]?)null);
        var bothNull = comparer.Equals(x: null, y: null);
        var nullAndEmpty = comparer.Equals(x: null, y: empty);
        var emptyAndNull = comparer.Equals(x: empty, y: null);
        var spanAndEmpty = comparer.Equals(ReadOnlySpan<SqlGroupCell>.Empty, []);
        var emptyHash = comparer.GetHashCode(empty);
        var spanHash = comparer.GetHashCode(empty.AsSpan());

        await Assert.That(nullHash).IsEqualTo(0);
        await Assert.That(bothNull).IsTrue();
        await Assert.That(nullAndEmpty).IsFalse();
        await Assert.That(emptyAndNull).IsFalse();
        await Assert.That(spanAndEmpty).IsTrue();
        await Assert.That(spanHash).IsEqualTo(emptyHash);
    }

    /// <summary>Alternate insertion copies a borrowed key so later source mutations cannot corrupt it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AlternateInsertionCopiesKey()
    {
        var comparer = new SqlGroupCell.Comparer();
        const int originalNumber = 42;
        const int changedNumber = 99;
        const int storedValue = 12;
        var dictionary = new Dictionary<SqlGroupCell[], int>(comparer);
        var lookup = dictionary.GetAlternateLookup<ReadOnlySpan<SqlGroupCell>>();
        SqlGroupCell[] source = [new(originalNumber, null), new(null, "group")];
        SqlGroupCell[] original = [new(originalNumber, null), new(null, "group")];
        var added = lookup.TryAdd(source.AsSpan(), storedValue);
        source[0] = new(changedNumber, null);
        source[1] = new(null, "changed");
        var foundOriginal = lookup.TryGetValue(original.AsSpan(), out var value);
        var foundChanged = lookup.ContainsKey(source.AsSpan());

        await Assert.That(added).IsTrue();
        await Assert.That(foundOriginal).IsTrue();
        await Assert.That(value).IsEqualTo(storedValue);
        await Assert.That(foundChanged).IsFalse();
        await Assert.That(dictionary.ContainsKey(original)).IsTrue();
    }

    /// <summary>Created keys are independent copies even before dictionary insertion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CreateCopiesSpan()
    {
        var comparer = new SqlGroupCell.Comparer();
        SqlGroupCell[] source = [new(1, null), new(null, "before")];
        var created = comparer.Create(source.AsSpan());
        source[1] = new(null, "after");

        await Assert.That(ReferenceEquals(source, created)).IsFalse();
        await Assert.That(created[1].Text).IsEqualTo("before");
    }

    /// <summary>Distinct keys remain independently retrievable when their hashes collide.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollidingKeysRemainDistinct()
    {
        var dictionary = new Dictionary<SqlGroupCell[], int>(new CollidingComparer());
        const int secondEntryValue = 2;
        const int thirdEntryValue = 3;
        const int expectedCount = 3;
        var lookup = dictionary.GetAlternateLookup<ReadOnlySpan<SqlGroupCell>>();
        SqlGroupCell[] first = [new(null, "a"), new(1, null)];
        SqlGroupCell[] second = [new(null, "A"), new(1, null)];
        SqlGroupCell[] third = [new(1, null), new(null, "a")];
        var addedFirst = lookup.TryAdd(first.AsSpan(), 1);
        var addedSecond = lookup.TryAdd(second.AsSpan(), secondEntryValue);
        var addedThird = lookup.TryAdd(third.AsSpan(), thirdEntryValue);
        var foundFirst = lookup.TryGetValue(first.AsSpan(), out var firstValue);
        var foundSecond = lookup.TryGetValue(second.AsSpan(), out var secondValue);
        var foundThird = lookup.TryGetValue(third.AsSpan(), out var thirdValue);

        await Assert.That(addedFirst && addedSecond && addedThird).IsTrue();
        await Assert.That(foundFirst && foundSecond && foundThird).IsTrue();
        await Assert.That(firstValue).IsEqualTo(1);
        await Assert.That(secondValue).IsEqualTo(secondEntryValue);
        await Assert.That(thirdValue).IsEqualTo(thirdEntryValue);
        await Assert.That(dictionary.Count).IsEqualTo(expectedCount);
    }

    /// <summary>Forces collisions while retaining the production comparison and copy behavior.</summary>
    private sealed class CollidingComparer : IEqualityComparer<SqlGroupCell[]>, IAlternateEqualityComparer<ReadOnlySpan<SqlGroupCell>, SqlGroupCell[]>
    {
        /// <summary>The production comparer under test.</summary>
        private readonly SqlGroupCell.Comparer _inner = new();

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(SqlGroupCell[]? x, SqlGroupCell[]? y) => _inner.Equals(x, y);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(ReadOnlySpan<SqlGroupCell> alternate, SqlGroupCell[] other) => _inner.Equals(alternate, other);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int GetHashCode(SqlGroupCell[] obj) => 0;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int GetHashCode(ReadOnlySpan<SqlGroupCell> alternate) => 0;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SqlGroupCell[] Create(ReadOnlySpan<SqlGroupCell> alternate) => _inner.Create(alternate);
    }
}

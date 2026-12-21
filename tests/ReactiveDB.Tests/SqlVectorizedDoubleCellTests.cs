// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks double grouping in compact composite cells.</summary>
public sealed class SqlVectorizedDoubleCellTests
{
    /// <summary>Only flagged positions canonicalize signed zero and NaN payloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FlagsSelectFloatingSemantics()
    {
        var flags = new[] { true };
        var comparer = new SqlGroupCell.Comparer(flags);
        flags[0] = false;
        SqlGroupCell[] positive = [new(0, null), new(0, "key")];
        SqlGroupCell[] negative = [new(long.MinValue, null), new(0, "key")];
        await Assert.That(comparer.Equals(positive, negative)).IsTrue();
        await Assert.That(comparer.GetHashCode(positive)).IsEqualTo(comparer.GetHashCode(negative));
        await Assert.That(new SqlGroupCell.Comparer().Equals(positive, negative)).IsFalse();
        await Assert.That(new SqlGroupCell.Comparer([false]).Equals(positive, negative)).IsFalse();
        SqlGroupCell[] tail = [new(0, null), new(long.MinValue, "key")];
        await Assert.That(comparer.Equals(positive, tail)).IsFalse();
        const long firstNaN = 0x7ff8000000000001;
        const long secondNaN = 0x7ff8000000000002;
        SqlGroupCell[] first = [new(firstNaN, null)];
        SqlGroupCell[] second = [new(secondNaN, null)];
        await Assert.That(comparer.Equals(first, second)).IsTrue();
        await Assert.That(comparer.GetHashCode(first)).IsEqualTo(comparer.GetHashCode(second));
    }

    /// <summary>Alternate span lookups hit stored equal keys and distinguish nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AlternateLookupUsesFloatingEquality()
    {
        var comparer = new SqlGroupCell.Comparer([true, false]);
        var dictionary = new Dictionary<SqlGroupCell[], int>(comparer);
        SqlGroupCell[] stored = [new(0, null), new(null, "text")];
        dictionary.Add(stored, 1);
        var alternate = dictionary.GetAlternateLookup<ReadOnlySpan<SqlGroupCell>>();
        SqlGroupCell[] equal = [new(long.MinValue, null), new(null, "text")];
        await Assert.That(alternate.TryGetValue(equal, out var found)).IsTrue();
        await Assert.That(found).IsEqualTo(1);
        await Assert.That(comparer.GetHashCode(equal.AsSpan())).IsEqualTo(comparer.GetHashCode(stored));
        SqlGroupCell[] missing = [new(null, null), new(null, "text")];
        await Assert.That(alternate.ContainsKey(missing)).IsFalse();
        const int missingId = 2;
        dictionary.Add(missing, missingId);
        await Assert.That(alternate.TryGetValue(missing.AsSpan(), out found)).IsTrue();
        await Assert.That(found).IsEqualTo(missingId);
        await Assert.That(comparer.Equals((SqlGroupCell[]?)null, null)).IsTrue();
        await Assert.That(comparer.Equals(stored, null)).IsFalse();
        await Assert.That(comparer.GetHashCode((SqlGroupCell[]?)null)).IsEqualTo(0);
        await Assert.That(comparer.Equals(ReadOnlySpan<SqlGroupCell>.Empty, equal)).IsFalse();
    }
}

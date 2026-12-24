// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks stable slot assignment for compact and general set keys.</summary>
public sealed class IntegerSetSlotTests
{
    /// <summary>A single-component key width.</summary>
    private const int SingleWidth = 1;

    /// <summary>A two-component key width.</summary>
    private const int PairWidth = 2;

    /// <summary>A key width outside the compact representation.</summary>
    private const int WideWidth = 3;

    /// <summary>The slot assigned to the third distinct key.</summary>
    private const int ThirdSlot = 2;

    /// <summary>The slot assigned to the fourth distinct key.</summary>
    private const int FourthSlot = 3;

    /// <summary>The slot assigned to the fifth distinct key.</summary>
    private const int FifthSlot = 4;

    /// <summary>A non-integer value that forces promotion to the general index.</summary>
    private const string OtherValue = "other";

    /// <summary>Assigns dense slots to nullable integer keys in first-occurrence order.</summary>
    /// <param name="enabled">Whether compact storage is enabled.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task SingleKeysKeepDenseStableSlots(bool enabled)
    {
        var comparer = new TupleComparer();
        var slots = new SqlIntegerSetSlots(SingleWidth, comparer, enabled);
        (object?[] Key, int Slot, bool Exists)[] probes =
        [
            ([null], 0, false),
            ([int.MinValue], 1, false),
            ([int.MaxValue], ThirdSlot, false),
            ([0], FourthSlot, false),
            ([int.MinValue], 1, true),
            ([null], 0, true),
            ([int.MaxValue], ThirdSlot, true),
            ([0], FourthSlot, true),
        ];

        await CheckProbes(slots, SingleWidth, probes);
        await Assert.That(comparer.HashCalls > 0).IsEqualTo(!enabled);
    }

    /// <summary>Distinguishes null positions and integer extrema in pair keys.</summary>
    /// <param name="enabled">Whether compact storage is enabled.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PairKeysKeepDenseStableSlots(bool enabled)
    {
        var comparer = new TupleComparer();
        var slots = new SqlIntegerSetSlots(PairWidth, comparer, enabled);
        (object?[] Key, int Slot, bool Exists)[] probes =
        [
            ([null, null], 0, false),
            ([null, int.MinValue], 1, false),
            ([int.MinValue, null], ThirdSlot, false),
            ([int.MaxValue, int.MinValue], FourthSlot, false),
            ([int.MinValue, int.MaxValue], FifthSlot, false),
            ([null, int.MinValue], 1, true),
            ([int.MaxValue, int.MinValue], FourthSlot, true),
            ([null, null], 0, true),
            ([int.MinValue, int.MaxValue], FifthSlot, true),
            ([int.MinValue, null], ThirdSlot, true),
        ];

        await CheckProbes(slots, PairWidth, probes);
        await Assert.That(comparer.HashCalls > 0).IsEqualTo(!enabled);
    }

    /// <summary>Uses the supplied comparer for unsupported key widths regardless of the enabled flag.</summary>
    /// <param name="width">Tuple width.</param>
    /// <param name="enabled">Whether compact storage is enabled.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, true)]
    [Arguments(0, false)]
    [Arguments(WideWidth, true)]
    [Arguments(WideWidth, false)]
    public async Task OtherWidthsUseGeneralComparer(int width, bool enabled)
    {
        var comparer = new TupleComparer();
        var slots = new SqlIntegerSetSlots(width, comparer, enabled);
        (object?[] Key, int Slot, bool Exists)[] probes = width == 0
            ? [([], 0, false), ([], 0, true)]
            : [([null, int.MinValue, int.MaxValue], 0, false), ([0, null, 0], 1, false), ([null, int.MinValue, int.MaxValue], 0, true), ([0, null, 0], 1, true)];

        await CheckProbes(slots, width, probes);
        await Assert.That(comparer.HashCalls > 0).IsTrue();
    }

    /// <summary>Preserves preexisting slots when an unsupported value promotes a compact index.</summary>
    /// <param name="width">Tuple width.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(SingleWidth)]
    [Arguments(PairWidth)]
    public async Task PromotionPreservesEarlierSlots(int width)
    {
        var comparer = new TupleComparer();
        var slots = new SqlIntegerSetSlots(width, comparer, true);
        (object?[] Key, int Slot, bool Exists)[] probes = width == SingleWidth
            ? [
                ([null], 0, false), ([int.MinValue], 1, false), ([OtherValue], ThirdSlot, false),
                ([int.MinValue], 1, true), ([null], 0, true), ([OtherValue], ThirdSlot, true), ([int.MaxValue], FourthSlot, false),
            ]
            : [
                ([null, int.MinValue], 0, false), ([int.MaxValue, null], 1, false), ([OtherValue, null], ThirdSlot, false),
                ([int.MaxValue, null], 1, true), ([null, int.MinValue], 0, true), ([OtherValue, null], ThirdSlot, true),
                ([int.MinValue, int.MaxValue], FourthSlot, false),
            ];

        await CheckProbes(slots, width, probes);
        await Assert.That(comparer.HashCalls > 0).IsTrue();
    }

    /// <summary>Reuses the probe returned by each lookup and verifies its slot and duplicate flag.</summary>
    /// <param name="slots">Index under test.</param>
    /// <param name="width">Tuple width.</param>
    /// <param name="probes">Keys and expected outcomes in lookup order.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckProbes(SqlIntegerSetSlots slots, int width, (object?[] Key, int Slot, bool Exists)[] probes)
    {
        var key = new object?[width];
        foreach (var probe in probes)
        {
            Array.Copy(probe.Key, key, width);
            var actual = slots.Locate(ref key, out var exists);
            await Assert.That(actual).IsEqualTo(probe.Slot);
            await Assert.That(exists).IsEqualTo(probe.Exists);
        }
    }

    /// <summary>Compares tuple components structurally and records general-index use.</summary>
    private sealed class TupleComparer : IEqualityComparer<object?[]>
    {
        /// <summary>Gets the number of hash requests.</summary>
        public int HashCalls { get; private set; }

        /// <inheritdoc />
        public bool Equals(object?[]? x, object?[]? y) =>
            ReferenceEquals(x, y) || (x is not null && y is not null && x.SequenceEqual(y));

        /// <inheritdoc />
        public int GetHashCode(object?[] obj)
        {
            HashCalls++;
            HashCode hash = default;
            foreach (var value in obj)
            {
                hash.Add(value);
            }

            return hash.ToHashCode();
        }
    }
}

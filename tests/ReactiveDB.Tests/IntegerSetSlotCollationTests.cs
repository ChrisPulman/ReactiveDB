// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that generic set slots honor the supplied string collation.</summary>
public sealed class IntegerSetSlotCollationTests
{
    /// <summary>Width of the single-column keys.</summary>
    private const int KeyWidth = 1;

    /// <summary>Slot assigned to the first distinct key.</summary>
    private const int FirstSlot = 0;

    /// <summary>Slot assigned to the second distinct key.</summary>
    private const int SecondSlot = 1;

    /// <summary>Slot assigned to the third distinct key.</summary>
    private const int ThirdSlot = 2;

    /// <summary>First spelling of the first string key.</summary>
    private const string FirstText = "Alpha";

    /// <summary>Case variant of the first string key.</summary>
    private const string FirstTextVariant = "aLPHA";

    /// <summary>First spelling of the second string key.</summary>
    private const string SecondText = "Beta";

    /// <summary>Case variant of the second string key.</summary>
    private const string SecondTextVariant = "bETA";

    /// <summary>Null remains distinct when a string promotes an enabled integer slot map.</summary>
    /// <param name="enabled">Whether integer specialization is enabled.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task NullThenStringsPreserveCollation(bool enabled)
    {
        var slots = new SqlIntegerSetSlots(KeyWidth, new CaseInsensitiveKeyComparer(), enabled);

        await VerifyLocate(slots, null, FirstSlot, false);
        await VerifyLocate(slots, FirstText, SecondSlot, false);
        await VerifyLocate(slots, FirstTextVariant, SecondSlot, true);
        await VerifyLocate(slots, null, FirstSlot, true);
        await VerifyLocate(slots, SecondText, ThirdSlot, false);
        await VerifyLocate(slots, SecondTextVariant, ThirdSlot, true);
    }

    /// <summary>A first string uses the supplied collation in both slot modes.</summary>
    /// <param name="enabled">Whether integer specialization is enabled.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task FirstStringPreservesCollation(bool enabled)
    {
        var slots = new SqlIntegerSetSlots(KeyWidth, new CaseInsensitiveKeyComparer(), enabled);

        await VerifyLocate(slots, FirstText, FirstSlot, false);
        await VerifyLocate(slots, FirstTextVariant, FirstSlot, true);
        await VerifyLocate(slots, null, SecondSlot, false);
        await VerifyLocate(slots, null, SecondSlot, true);
        await VerifyLocate(slots, SecondText, ThirdSlot, false);
        await VerifyLocate(slots, SecondTextVariant, ThirdSlot, true);
    }

    /// <summary>Checks both the returned slot and whether it was already present.</summary>
    /// <param name="slots">Slot map under test.</param>
    /// <param name="value">Single key value.</param>
    /// <param name="expectedSlot">Expected stable slot.</param>
    /// <param name="expectedExists">Whether the key should already exist.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyLocate(SqlIntegerSetSlots slots, object? value, int expectedSlot, bool expectedExists)
    {
        object?[] key = [value];
        var slot = slots.Locate(ref key, out var exists);

        await Assert.That(slot).IsEqualTo(expectedSlot);
        await Assert.That(exists).IsEqualTo(expectedExists);
    }

    /// <summary>Compares single-column keys with case-insensitive string equality.</summary>
    private sealed class CaseInsensitiveKeyComparer : IEqualityComparer<object?[]>
    {
        /// <inheritdoc/>
        public bool Equals(object?[]? x, object?[]? y) =>
            ReferenceEquals(x, y) || (x is not null && y is not null
                && (x[FirstSlot] is string first && y[FirstSlot] is string second
                    ? StringComparer.OrdinalIgnoreCase.Equals(first, second)
                    : object.Equals(x[FirstSlot], y[FirstSlot])));

        /// <inheritdoc/>
        public int GetHashCode(object?[] obj) => obj[FirstSlot] is string value
            ? StringComparer.OrdinalIgnoreCase.GetHashCode(value)
            : obj[FirstSlot]?.GetHashCode() ?? 0;
    }
}

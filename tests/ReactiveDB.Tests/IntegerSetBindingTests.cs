// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks eligibility after SQL name and type alignment.</summary>
public sealed class IntegerSetBindingTests
{
    /// <summary>Common integer type after coercion.</summary>
    private const string Integer = "INTEGER";

    /// <summary>Requires unique labels and matching integer declarations.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RequiresAlignedIntegerColumns()
    {
        string[] pair = ["sensor", "reading"];
        string?[] types = [Integer, Integer];
        string[] single = ["sensor"];
        await Assert.That(SqlIntegerSet.Supports([], [])).IsFalse();
        await Assert.That(SqlIntegerSet.Supports(single, null)).IsFalse();
        await Assert.That(SqlIntegerSet.Supports(single, types)).IsFalse();
        await Assert.That(SqlIntegerSet.Supports(single, [Integer])).IsTrue();
        await Assert.That(SqlIntegerSet.Supports(single, ["DOUBLE"])).IsFalse();
        await Assert.That(SqlIntegerSet.Supports(pair, [Integer, null])).IsFalse();
        await Assert.That(SqlIntegerSet.Supports(["device", "DEVICE"], types)).IsFalse();
        await Assert.That(SqlIntegerSet.Supports(pair, types)).IsTrue();
    }
}

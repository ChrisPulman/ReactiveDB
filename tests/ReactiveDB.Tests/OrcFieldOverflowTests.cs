// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cumulative stripe-row arithmetic through independently encoded public metadata reads.</summary>
public sealed class OrcFieldOverflowTests
{
    /// <summary>Header and a zero-byte stripe declaring ulong.MaxValue rows.</summary>
    private const string Prefix = "4F52431A13080310001800200028FFFFFFFFFFFFFFFFFF01";

    /// <summary>A following one-row stripe must not wrap the total back to zero.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsWrappedStripeRowTotal()
    {
        // Two zero-byte stripes at offset three precede an empty struct schema.
        // The file row count claims zero, matching only an unchecked wrapped sum.
        const string suffix = "1A0A080310001800200028012202080C30000827100004";
        var file = Convert.FromHexString(Prefix + suffix);
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Adding an empty stripe at the exact unsigned boundary remains valid metadata.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AcceptsNonoverflowingBoundaryTotal()
    {
        const string suffix = "1A0A080310001800200028002202080C30FFFFFFFFFFFFFFFFFF010830100004";
        var metadata = OrcFile.ReadMetadata(Convert.FromHexString(Prefix + suffix));
        const int expectedStripes = 2;
        await Assert.That(metadata.RowCount).IsEqualTo(ulong.MaxValue);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(expectedStripes);
    }
}

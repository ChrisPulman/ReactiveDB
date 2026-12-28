// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks delta counts against the available encoded block headers.</summary>
public sealed class ParquetDeltaAllocationTests
{
    /// <summary>A short stream cannot supply a page of hybrid values.</summary>
    /// <param name="header">Repeated or bit-packed run header.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(5)]
    public async Task RejectsImpossibleHybridCount(int header)
    {
        const int count = 100_000;
        byte[] data = [(byte)header, 0];
        await Assert.That(() => ParquetRle.Decode(data, 1, count))
            .Throws<InvalidDataException>().WithMessage("Hybrid count exceeds encoded run capacity.");
    }

    /// <summary>Long repeated runs still fit a small encoded stream.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AcceptsCompactRuns()
    {
        const int count = 100;
        byte[] data = [200, 1, 1];
        var expected = new uint[count];
        Array.Fill(expected, 1U);
        await Assert.That(ParquetRle.Decode(data, 1, count)).IsEquivalentTo(expected);
    }

    /// <summary>Rejects absent block headers before allocating the declared array.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsImpossibleBlockCountBeforeAllocation()
    {
        byte[] data = [128, 1, 4, 160, 141, 6, 0];
        await Assert.That(() => ParquetDeltaBinary.Decode(data, out _))
            .Throws<InvalidDataException>().WithMessage("Delta count exceeds encoded block capacity.");
    }
}

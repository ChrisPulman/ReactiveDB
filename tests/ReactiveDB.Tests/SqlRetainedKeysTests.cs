// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests retained ordering key validation and disposal.</summary>
public sealed class SqlRetainedKeysTests
{
    /// <summary>First calculation index.</summary>
    private const int FirstStep = 0;

    /// <summary>Second calculation index.</summary>
    private const int SecondStep = 1;

    /// <summary>Initial retained slot.</summary>
    private const int FirstSlot = 0;

    /// <summary>Initial calculated key ordinal.</summary>
    private const int FirstOrdinal = 0;

    /// <summary>Initial input position.</summary>
    private const int FirstPhysicalRow = 0;

    /// <summary>Invalid slot before the buffer.</summary>
    private const int NegativeSlot = -1;

    /// <summary>Slot beyond the addressable key range.</summary>
    private const int OverflowSlot = int.MaxValue;

    /// <summary>Rejects a missing instruction array.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Constructor_NullSteps_Throws() =>
        await Assert.That(static () => new SqlRetainedKeys(null!)).Throws<ArgumentNullException>();

    /// <summary>Rejects an empty instruction array.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Constructor_EmptySteps_Throws() =>
        await Assert.That(static () => new SqlRetainedKeys([])).Throws<ArgumentException>();

    /// <summary>Rejects negative slots before accessing computed values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Write_NegativeSlot_Throws()
    {
        using var keys = new SqlRetainedKeys([FirstStep]);
        await Assert.That(() => keys.Write(NegativeSlot, null!, FirstPhysicalRow)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects slot arithmetic overflow before accessing computed values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Write_OverflowSlot_Throws()
    {
        using var keys = new SqlRetainedKeys([FirstStep, SecondStep]);
        await Assert.That(() => keys.Write(OverflowSlot, null!, FirstPhysicalRow)).Throws<OverflowException>();
    }

    /// <summary>Rejects overflowing read offsets.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Read_OverflowSlot_Throws()
    {
        using var keys = new SqlRetainedKeys([FirstStep, SecondStep]);
        await Assert.That(() => keys.Read(OverflowSlot, FirstOrdinal)).Throws<OverflowException>();
    }

    /// <summary>Allows repeated disposal and rejects writes after disposal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task Dispose_Repeated_RejectsSubsequentWrite()
    {
        var keys = new SqlRetainedKeys([FirstStep]);
        keys.Dispose();
        keys.Dispose();
        await Assert.That(() => keys.Write(FirstSlot, null!, FirstPhysicalRow)).Throws<ObjectDisposedException>();
    }
}

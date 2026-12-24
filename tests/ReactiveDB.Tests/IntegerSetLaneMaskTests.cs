// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises validity bits in wide integer set keys.</summary>
public sealed class IntegerSetLaneMaskTests
{
    /// <summary>Key width spanning more than two validity words.</summary>
    private const int Width = 131;

    /// <summary>The last ordinal in the first validity word.</summary>
    private const int BeforeFirstBoundary = 63;

    /// <summary>The first ordinal in the second validity word.</summary>
    private const int AfterFirstBoundary = 64;

    /// <summary>The last ordinal in the second validity word.</summary>
    private const int BeforeSecondBoundary = 127;

    /// <summary>The first ordinal in the third validity word.</summary>
    private const int AfterSecondBoundary = 128;

    /// <summary>Distinguishes null from zero at every ordinal while reusing the probe.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WideKeysTrackEveryValidityBit()
    {
        var lanes = new SqlIntegerSetLanes(Width);
        await Assert.That(lanes.Accept()).IsTrue();
        await Assert.That(lanes.Accept()).IsFalse();

        for (var ordinal = 0; ordinal < Width; ordinal++)
        {
            lanes.Key[ordinal] = (true, 0L);
            await Assert.That(lanes.Accept()).IsTrue();
            await Assert.That(lanes.Accept()).IsFalse();

            lanes.Key[ordinal] = (false, 0L);
            await Assert.That(lanes.Accept()).IsFalse();
        }

        for (var ordinal = 0; ordinal < Width; ordinal++)
        {
            lanes.Key[ordinal] = (true, 0L);
            await Assert.That(lanes.Accept()).IsFalse();
            lanes.Key[ordinal] = (false, 0L);
        }

        await Assert.That(lanes.Accept()).IsFalse();
    }

    /// <summary>Reuses keys while neighboring validity bits cross word boundaries.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WideKeyValidityDoesNotLeakAcrossWordBoundaries()
    {
        var lanes = new SqlIntegerSetLanes(Width);
        int[] ordinals = [BeforeFirstBoundary, AfterFirstBoundary, BeforeSecondBoundary, AfterSecondBoundary];
        await Assert.That(lanes.Accept()).IsTrue();

        foreach (var ordinal in ordinals)
        {
            lanes.Key[ordinal] = (true, 0L);
            await Assert.That(lanes.Accept()).IsTrue();
            await Assert.That(lanes.Accept()).IsFalse();
        }

        foreach (var ordinal in ordinals)
        {
            lanes.Key[ordinal] = (false, 0L);
            await Assert.That(lanes.Accept()).IsEqualTo(ordinal != AfterSecondBoundary);
            await Assert.That(lanes.Accept()).IsFalse();
        }

        foreach (var ordinal in ordinals)
        {
            lanes.Key[ordinal] = (true, 0L);
            await Assert.That(lanes.Accept()).IsFalse();
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mixed text and integer set keys across validity-word boundaries.</summary>
public sealed class IntegerSetTextWideTests
{
    /// <summary>Checks that text and integer lanes retain their values across the first boundary.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task MixedKeysAcrossFirstBoundaryAreDeduplicatedByValue()
    {
        const string sample = "alpha";
        const int width = 65;
        const int beforeBoundary = 63;
        const int afterBoundary = 64;
        const long ignoredBits = 42;
        const long initialInteger = 37;
        const long changedInteger = 38;
        var lanes = new SqlIntegerSetLanes(width);
        lanes.Key[0] = (false, ignoredBits);
        lanes.Key[62] = (true, initialInteger);
        lanes.SetText(beforeBoundary, null);
        lanes.SetText(afterBoundary, sample);

        await Assert.That(lanes.Accept()).IsTrue();

        // Invalid integer payloads and separately allocated equal text represent the same key.
        lanes.Key[0] = (false, -1);
        lanes.SetText(afterBoundary, new(sample.AsSpan()));
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetText(beforeBoundary, string.Empty);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(beforeBoundary, null);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetText(afterBoundary, "Alpha");
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(afterBoundary, sample);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.Key[62] = (true, changedInteger);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[62] = (true, initialInteger);
        await Assert.That(lanes.Accept()).IsFalse();
    }

    /// <summary>Checks distinct text and null lanes on both sides of the second boundary.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task MixedKeysAcrossSecondBoundaryRetainIndependentValidity()
    {
        const int width = 130;
        const int beforeFirstBoundary = 63;
        const int afterFirstBoundary = 64;
        const int beforeSecondBoundary = 127;
        const int afterSecondBoundary = 128;
        const long initialInteger = -17;
        const long ignoredBits = 99;
        var lanes = new SqlIntegerSetLanes(width);
        lanes.Key[0] = (true, initialInteger);
        lanes.Key[62] = (true, 0);
        lanes.Key[65] = (false, ignoredBits);
        lanes.Key[129] = (true, long.MaxValue);
        lanes.SetText(beforeFirstBoundary, "before-first");
        lanes.SetText(afterFirstBoundary, "after-first");
        lanes.SetText(beforeSecondBoundary, null);
        lanes.SetText(afterSecondBoundary, string.Empty);

        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[65] = (false, -ignoredBits);
        lanes.SetText(afterSecondBoundary, string.Empty);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetText(beforeSecondBoundary, string.Empty);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(beforeSecondBoundary, null);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetText(afterSecondBoundary, null);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(afterSecondBoundary, string.Empty);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetText(beforeSecondBoundary, "tail");
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(beforeSecondBoundary, null);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.Key[129] = (true, long.MinValue);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[129] = (true, long.MaxValue);
        await Assert.That(lanes.Accept()).IsFalse();
    }
}

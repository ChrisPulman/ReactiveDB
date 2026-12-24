// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable integer lane equality at boundary values.</summary>
public sealed class IntegerSetLaneNullTests
{
    /// <summary>Number of lanes in a single-component key.</summary>
    private const int SingleWidth = 1;

    /// <summary>Number of lanes in a two-component key.</summary>
    private const int PairWidth = 2;

    /// <summary>First component index.</summary>
    private const int First = 0;

    /// <summary>Second component index.</summary>
    private const int Second = 1;

    /// <summary>A nonzero payload that must be ignored for an invalid lane.</summary>
    private const long Garbage = 37;

    /// <summary>A second ignored payload distinguishes null normalization from exact bit matching.</summary>
    private const long OtherGarbage = -91;

    /// <summary>Null ignores its payload while zero and both signed boundaries remain distinct.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SingleLaneNormalizesNullAndKeepsSignedBoundariesDistinct()
    {
        var lanes = new SqlIntegerSetLanes(SingleWidth);
        lanes.Key[First] = (false, Garbage);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[First] = (false, OtherGarbage);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.Key[First] = (false, 0);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.Key[First] = (true, 0);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[First] = (true, long.MinValue);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[First] = (true, long.MaxValue);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[First] = (true, 0);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.Key[First] = (true, long.MinValue);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.Key[First] = (true, long.MaxValue);
        await Assert.That(lanes.Accept()).IsFalse();
    }

    /// <summary>All validity masks remain distinct and component order is significant.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PairLanesNormalizeEachNullAndPreserveMaskAndOrder()
    {
        var lanes = new SqlIntegerSetLanes(PairWidth);
        lanes.Key[First] = (false, Garbage);
        lanes.Key[Second] = (false, OtherGarbage);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[First] = (false, OtherGarbage);
        lanes.Key[Second] = (false, Garbage);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.Key[First] = (true, 0);
        lanes.Key[Second] = (false, Garbage);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[Second] = (false, OtherGarbage);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.Key[First] = (false, Garbage);
        lanes.Key[Second] = (true, 0);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[First] = (false, OtherGarbage);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.Key[First] = (true, 0);
        lanes.Key[Second] = (true, 0);
        await Assert.That(lanes.Accept()).IsTrue();
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.Key[First] = (true, long.MinValue);
        lanes.Key[Second] = (true, long.MaxValue);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.Key[First] = (true, long.MaxValue);
        lanes.Key[Second] = (true, long.MinValue);
        await Assert.That(lanes.Accept()).IsTrue();
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.Key[First] = (true, long.MinValue);
        lanes.Key[Second] = (true, long.MaxValue);
        await Assert.That(lanes.Accept()).IsFalse();
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks anchor selection independently of partition ordering.</summary>
public sealed class FillAnchorTests
{
    /// <summary>Uses the first sample at each coordinate in ascending order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AscendingDuplicateAnchors()
    {
        const int two = 2;
        const int four = 4;
        const int ten = 10;
        const int twenty = 20;
        const int forty = 40;
        const int hundred = 100;
        const int fourHundred = 400;
        object?[] axis = [0, 0, two, four, four];
        object?[] samples = [0, hundred, null, forty, fourHundred];

        await Assert.That(FillProbe.At(axis, samples, two)).IsEqualTo(twenty);
        await Assert.That(FillProbe.At([0, 0, four], [ten, null, forty], 1)).IsEqualTo(ten);
    }

    /// <summary>Uses the first sample at each coordinate in descending order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescendingDuplicateAnchors()
    {
        const int two = 2;
        const int four = 4;
        const int twenty = 20;
        const int forty = 40;
        const int hundred = 100;
        const int fourHundred = 400;
        object?[] axis = [four, four, two, 0, 0];
        object?[] samples = [forty, fourHundred, null, 0, hundred];

        await Assert.That(FillProbe.At(axis, samples, two)).IsEqualTo(twenty);
    }

    /// <summary>Selects first duplicates even when coordinates are nonmonotonic.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnorderedDuplicateAnchors()
    {
        const int two = 2;
        const int three = 3;
        const int four = 4;
        const int twenty = 20;
        const int forty = 40;
        const int hundred = 100;
        const int fourHundred = 400;
        object?[] axis = [four, 0, four, two, 0];
        object?[] samples = [forty, 0, fourHundred, null, hundred];

        await Assert.That(FillProbe.At(axis, samples, three)).IsEqualTo(twenty);
    }

    /// <summary>Extrapolates from the nearest two distinct coordinates at either edge.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtrapolatesBothEdges()
    {
        const int two = 2;
        const int three = 3;
        const int ten = 10;
        const int thirty = 30;
        const int forty = 40;
        object?[] axis = [three, two, -1, 0];
        object?[] samples = [null, thirty, null, ten];

        await Assert.That(FillProbe.At(axis, samples, 0)).IsEqualTo(forty);
        await Assert.That(FillProbe.At(axis, samples, two)).IsEqualTo(0);
    }

    /// <summary>Returns null when duplicate anchors contain only one distinct coordinate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateCoordinateAloneCannotFill()
    {
        const int two = 2;
        const int ten = 10;
        const int twenty = 20;
        object?[] axis = [1, 1, 1];
        object?[] samples = [ten, twenty, null];

        await Assert.That(FillProbe.At(axis, samples, two)).IsNull();
    }

    /// <summary>Returns original samples and leaves missing samples with null coordinates unfilled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullCoordinatesAndOriginalSamples()
    {
        const int two = 2;
        const int three = 3;
        const int ten = 10;
        const int twenty = 20;
        object?[] axis = [null, null, 0, two];
        object?[] samples = [null, ten, 0, twenty];

        await Assert.That(FillProbe.At(axis, samples, 0)).IsNull();
        await Assert.That(FillProbe.At(axis, samples, 1)).IsEqualTo(ten);
        await Assert.That(FillProbe.At(axis, samples, three)).IsEqualTo(twenty);
    }
}

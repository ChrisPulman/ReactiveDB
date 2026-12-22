// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks fill interpolation for nanosecond timestamps.</summary>
public sealed class FillNanoTests
{
    /// <summary>Uses exact nanosecond coordinates beyond double precision.</summary>
    /// <param name="adjusted">Whether the coordinates are adjusted to UTC.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TimestampCoordinates(bool adjusted)
    {
        const long origin = 9_007_199_254_740_993;
        const int two = 2;
        object?[] axis = [new NanosecondTimestamp(origin, adjusted), new NanosecondTimestamp(origin + 1, adjusted), new NanosecondTimestamp(origin + two, adjusted)];
        object?[] samples = [0L, null, (long)two];

        await Assert.That(FillProbe.At(axis, samples, 1)).IsEqualTo(1L);
    }

    /// <summary>Preserves nanoseconds and UTC adjustment when filling timestamp samples.</summary>
    /// <param name="adjusted">Whether the samples are adjusted to UTC.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TimestampSamples(bool adjusted)
    {
        const long origin = 9_007_199_254_740_993;
        const int two = 2;
        var first = new NanosecondTimestamp(origin, adjusted);
        var last = new NanosecondTimestamp(origin + two, adjusted);

        await Assert.That(FillProbe.Mid(first, last)).IsEqualTo(new NanosecondTimestamp(origin + 1, adjusted));
    }

    /// <summary>Interpolates coordinates and samples before the Unix epoch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NegativeEpoch()
    {
        const int two = 2;
        const int four = 4;
        object?[] axis = [new NanosecondTimestamp(-four, false), new NanosecondTimestamp(-two, false), new NanosecondTimestamp(0, false)];
        object?[] samples = [new NanosecondTimestamp(-four, true), null, new NanosecondTimestamp(0, true)];

        await Assert.That(FillProbe.At(axis, samples, 1)).IsEqualTo(new NanosecondTimestamp(-two, true));
    }

    /// <summary>Extrapolates timestamp samples at both partition edges.</summary>
    /// <param name="adjusted">Whether the samples are adjusted to UTC.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExtrapolatesTimestampSamples(bool adjusted)
    {
        const int two = 2;
        const int three = 3;
        const int four = 4;
        object?[] axis = [0, 1, two, three];
        object?[] samples = [null, new NanosecondTimestamp(-two, adjusted), new NanosecondTimestamp(0, adjusted), null];

        await Assert.That(FillProbe.At(axis, samples, 0)).IsEqualTo(new NanosecondTimestamp(-four, adjusted));
        await Assert.That(FillProbe.At(axis, samples, three)).IsEqualTo(new NanosecondTimestamp(two, adjusted));
    }
}

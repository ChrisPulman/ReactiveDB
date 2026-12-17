// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests coordinate conversions independently of query parsing.</summary>
public sealed class DigestValueTests
{
    /// <summary>Confirms narrow temporal spans, unsigned values and wide numeric coordinates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Coordinates()
    {
        const decimal median = 0.5M;
        const int two = 2;
        var date = DateOnly.MinValue;
        var stamp = DateTime.UnixEpoch;
        var time = TimeOnly.MinValue;
        (object Low, object High, object Expected)[] inputs =
        [
            (date, date.AddDays(two), date.AddDays(1)),
            (stamp, stamp.AddSeconds(two), stamp.AddSeconds(1)),
            (time, time.AddHours(two), time.AddHours(1)),
            ((byte)0, (byte)two, (byte)1),
            ((sbyte)0, (sbyte)two, (sbyte)1),
            ((short)0, (short)two, (short)1),
            ((ushort)0, (ushort)two, (ushort)1),
            (0M, two, 1M),
            (0, (decimal)two, 1M),
            (0U, (uint)two, 1U),
            (0UL, (ulong)two, 1UL),
            (Int128.Zero, (Int128)two, Int128.One),
            (0F, (float)two, 1F),
        ];
        foreach (var (low, high, expected) in inputs)
        {
            var digest = new SqlDigest();
            digest.Add(high);
            digest.Add(low);
            await Assert.That(digest.At(median)).IsEqualTo(expected);
        }
    }

    /// <summary>Skips nonfinite values without inventing observations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Nonfinite()
    {
        var digest = new SqlDigest();
        digest.Add(double.NaN);
        digest.Add(double.PositiveInfinity);
        await Assert.That(digest.HasValues).IsFalse();
        digest.Add(1D);
        await Assert.That(digest.At(1)).IsEqualTo(1D);
    }
}

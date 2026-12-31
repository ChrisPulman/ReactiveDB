// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies exact offset clocks.</summary>
public sealed class TimeWithOffsetTests
{
    /// <summary>Checks round trips and ordering across midnight.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RoundTrips()
    {
        const long second = 1_000_000;
        const long beyondDay = 86_400_000_001;
        const int beyondOffset = 57_600;
        const int maxOffset = beyondOffset - 1;
        const long day = beyondDay - 1;
        const int hour = 3_600;
        const int halfHour = 1_800;
        const long halfPastNoon = 45_000 * second;
        (string Text, long Local, int Offset)[] cases =
        [
            ("00:00:00.000001+15:59:59", 1, maxOffset),
            ("23:59:59.999999-15:59:59", day - 1, -maxOffset),
            ("24:00:00.000000+00:00:00", day, 0),
            ("24:00:00+00", day, 0),
            ("12:30:00+01", halfPastNoon, hour),
            ("12:30-01:30", halfPastNoon, -hour - halfHour),
        ];
        foreach (var (text, local, offset) in cases)
        {
            var expected = new TimeWithOffset(local, offset);
            var value = TimeWithOffset.Parse(text);
            await Assert.That(value).IsEqualTo(expected);
            await Assert.That(TimeWithOffset.Parse(value.ToString())).IsEqualTo(expected);
            await Assert.That(value.CompareTo(expected)).IsEqualTo(0);
            await Assert.That(value.GetHashCode()).IsEqualTo(expected.GetHashCode());
        }

        await Assert.That(new TimeWithOffset(0, 1).CompareTo(new(0, 0))).IsLessThan(0);
        await Assert.That(new TimeWithOffset(second, 1).CompareTo(new(0, 0))).IsLessThan(0);
        foreach (var text in new[] { (string?)null, string.Empty, "12:00", "99:00+01", "12:00+16", "12:00+01:60", "12:00+x", "12:00+1:2:3:4", "12:00+01:", "12:00+01::30", "12:00+" })
        {
            await Assert.That(TimeWithOffset.TryParse(text, out _)).IsFalse();
        }

        await Assert.That(static () => TimeWithOffset.Parse("bad")).Throws<FormatException>();
        await Assert.That(static () => TimeWithOffset.Parse(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new TimeWithOffset(-1, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new TimeWithOffset(beyondDay, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new TimeWithOffset(0, -beyondOffset)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new TimeWithOffset(0, beyondOffset)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(TimeWithOffset.ComparisonKeyVersion).IsEqualTo(1);
        IComparable comparable = default(TimeWithOffset);
        await Assert.That(comparable.CompareTo(null)).IsEqualTo(1);
        await Assert.That(comparable.CompareTo(default(TimeWithOffset))).IsEqualTo(0);
        await Assert.That(() => comparable.CompareTo("bad")).Throws<ArgumentException>();
    }
}

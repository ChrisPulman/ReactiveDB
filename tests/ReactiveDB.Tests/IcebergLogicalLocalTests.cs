// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks equality-delete keys for naive timestamp representations.</summary>
public sealed class IcebergLogicalLocalTests
{
    /// <summary>Nanoseconds in the sample fractional second.</summary>
    private const int Fraction = 123_456_700;

    /// <summary>Nanoseconds in a second.</summary>
    private const int NanosecondsPerSecond = 1_000_000_000;

    /// <summary>The Unix epoch seconds of the sample local clock.</summary>
    private const long SampleUnixSeconds = 1_420_070_401;

    /// <summary>Matches naive clocks across ORC, DateTime, and nanosecond representations.</summary>
    /// <param name="writerTimeZone">The UTC-equivalent ORC writer timezone.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UTC")]
    [Arguments("Etc/UTC")]
    [Arguments("GMT")]
    public async Task NaiveTimestampsCompareAcrossRepresentations(string writerTimeZone)
    {
        var clock = new DateTime(2015, 1, 1, 0, 0, 1, DateTimeKind.Unspecified).AddTicks(Fraction / TimeSpan.NanosecondsPerTick);
        var dateTime = new IcebergEqualityKey([clock]);
        var orc = new IcebergEqualityKey([new OrcTimestamp(1, Fraction, false, writerTimeZone)]);
        var nanos = new IcebergEqualityKey([new NanosecondTimestamp(((Int128)SampleUnixSeconds * NanosecondsPerSecond) + Fraction, false)]);

        await Assert.That(dateTime.Equals(orc)).IsTrue();
        await Assert.That(orc.Equals(dateTime)).IsTrue();
        await Assert.That(dateTime.Equals(nanos)).IsTrue();
        await Assert.That(nanos.Equals(orc)).IsTrue();
        await Assert.That(dateTime.GetHashCode()).IsEqualTo(orc.GetHashCode());
        await Assert.That(dateTime.GetHashCode()).IsEqualTo(nanos.GetHashCode());
        await Assert.That(new HashSet<IcebergEqualityKey> { dateTime }.Contains(orc)).IsTrue();
        await Assert.That(new HashSet<IcebergEqualityKey> { dateTime }.Contains(nanos)).IsTrue();
    }

    /// <summary>Distinguishes an identical UTC clock from a naive wall clock.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NaiveTimestampDoesNotEqualUtcInstant()
    {
        var clock = new DateTime(2015, 1, 1, 0, 0, 1, DateTimeKind.Unspecified).AddTicks(Fraction / TimeSpan.NanosecondsPerTick);
        var naive = new IcebergEqualityKey([clock]);
        var utc = new IcebergEqualityKey([DateTime.SpecifyKind(clock, DateTimeKind.Utc)]);

        await Assert.That(naive.Equals(utc)).IsFalse();
        await Assert.That(utc.Equals(naive)).IsFalse();
    }

    /// <summary>Rejects a local DateTime requiring a host timezone interpretation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LocalDateTimeIsRejected()
    {
        var clock = new DateTime(2015, 1, 1, 0, 0, 1, DateTimeKind.Local);
        await Assert.That(() => new IcebergEqualityKey([clock])).Throws<NotSupportedException>();
    }

    /// <summary>Rejects naive ORC timestamps without a UTC-equivalent writer timezone.</summary>
    /// <param name="writerTimeZone">The invalid or missing timezone.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("America/New_York")]
    public async Task NaiveOrcTimestampRequiresUtcWriterTimeZone(string? writerTimeZone)
    {
        var timestamp = new OrcTimestamp(1, Fraction, false, writerTimeZone);
        await Assert.That(() => new IcebergEqualityKey([timestamp])).Throws<NotSupportedException>();
    }

    /// <summary>Rejects ORC fractional nanoseconds outside a single second.</summary>
    /// <param name="nanoseconds">The invalid fractional nanosecond value.</param>
    /// <param name="isInstant">Whether the ORC value is an instant.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1, false)]
    [Arguments(NanosecondsPerSecond, false)]
    [Arguments(-1, true)]
    [Arguments(NanosecondsPerSecond, true)]
    public async Task OrcTimestampRejectsInvalidFraction(int nanoseconds, bool isInstant)
    {
        var timestamp = new OrcTimestamp(1, nanoseconds, isInstant, isInstant ? null : "UTC");
        await Assert.That(() => new IcebergEqualityKey([timestamp])).Throws<FormatException>();
    }
}

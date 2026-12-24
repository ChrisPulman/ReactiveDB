// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks raw signed temporal statistics and absent optional bounds.</summary>
public sealed class OrcTemporalStatsTests
{
    /// <summary>Date statistics protobuf field.</summary>
    private const int DateField = 7;

    /// <summary>Timestamp statistics protobuf field.</summary>
    private const int TimestampField = 9;

    /// <summary>Reads signed date limits and an independently negative minimum.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DateBoundsUseSignedInt32Days()
    {
        const int maximumField = 2;
        byte[] bounds = [.. OrcMetadataFixture.Signed(1, int.MinValue), .. OrcMetadataFixture.Signed(maximumField, int.MaxValue)];
        var stats = OrcMetadataFixture.Read(stats: OrcMetadataFixture.Blob(DateField, bounds)).Statistics[0];
        await Assert.That(stats.Date).IsNotNull();
        await Assert.That(stats.Date!.Minimum).IsEqualTo((int?)int.MinValue);
        await Assert.That(stats.Date.Maximum).IsEqualTo((int?)int.MaxValue);
        await Assert.That(stats.Timestamp).IsNull();
    }

    /// <summary>Rejects signed date bounds exceeding their declared int32 domain.</summary>
    /// <param name="field">Minimum or maximum field.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task DateOverflowIsRejected(int field)
    {
        var bounds = OrcMetadataFixture.Signed(field, (long)int.MaxValue + 1);
        await Assert.That(() => OrcMetadataFixture.Read(stats: OrcMetadataFixture.Blob(DateField, bounds))).Throws<FormatException>();
    }

    /// <summary>Preserves raw timestamp milliseconds, UTC bounds and nanosecond fields.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TimestampBoundsRetainEveryWireField()
    {
        const int maximum = 2;
        const int minimumUtc = 3;
        const int maximumUtc = 4;
        const int minimumNanos = 5;
        const int maximumNanos = 6;
        const long utcLow = -123;
        const long utcHigh = 456;
        byte[] bounds =
        [
            .. OrcMetadataFixture.Signed(1, long.MinValue), .. OrcMetadataFixture.Signed(maximum, long.MaxValue),
            .. OrcMetadataFixture.Signed(minimumUtc, utcLow), .. OrcMetadataFixture.Signed(maximumUtc, utcHigh),
            .. OrcMetadataFixture.Int(minimumNanos, 0), .. OrcMetadataFixture.Int(maximumNanos, uint.MaxValue),
        ];
        var stats = OrcMetadataFixture.Read(stats: OrcMetadataFixture.Blob(TimestampField, bounds)).Statistics[0];
        var expected = new OrcTimestampStatistics(long.MinValue, long.MaxValue, utcLow, utcHigh, 0, uint.MaxValue);
        await Assert.That(stats.Timestamp).IsEqualTo(expected);
    }

    /// <summary>Retains null for absent statistics and missing members of present messages.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PartialAndAbsentTemporalStatistics()
    {
        var absent = OrcMetadataFixture.Read(stats: []).Statistics[0];
        await Assert.That(absent.Date).IsNull();
        await Assert.That(absent.Timestamp).IsNull();
        var partial = OrcMetadataFixture.Read(stats:
            [.. OrcMetadataFixture.Blob(DateField, []), .. OrcMetadataFixture.Blob(TimestampField, OrcMetadataFixture.Signed(1, -1))]).Statistics[0];
        await Assert.That(partial.Date).IsEqualTo(new(null, null));
        await Assert.That(partial.Timestamp).IsEqualTo(new(-1, null, null, null, null, null));
    }
}

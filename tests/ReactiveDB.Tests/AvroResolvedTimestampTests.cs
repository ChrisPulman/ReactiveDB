// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Verifies logical timestamp conversion after Avro schema resolution.</summary>
public sealed class AvroResolvedTimestampTests
{
    /// <summary>Unannotated writer long schema.</summary>
    private const string LongSchema = "\"long\"";

    /// <summary>Unannotated writer int schema.</summary>
    private const string IntSchema = "\"int\"";

    /// <summary>Physical count used to exercise negative timestamps and promotion.</summary>
    private const int Sample = -1234;

    /// <summary>Reader timestamp units and kind apply to direct, promoted and default values.</summary>
    /// <param name="logical">Reader logical annotation.</param>
    /// <param name="utc">Whether the timestamp is UTC.</param>
    /// <param name="ticksPerUnit">Ticks per physical unit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("timestamp-millis", true, TimeSpan.TicksPerMillisecond)]
    [Arguments("timestamp-micros", true, 10L)]
    [Arguments("local-timestamp-millis", false, TimeSpan.TicksPerMillisecond)]
    [Arguments("local-timestamp-micros", false, 10L)]
    public async Task ResolvesTimestampValues(string logical, bool utc, long ticksPerUnit)
    {
        var reader = Schema(logical);
        object?[] values =
        [
            await AvroLogicalResolutionFixture.ValueAsync(LongSchema, reader, (long)Sample),
            await AvroLogicalResolutionFixture.ValueAsync(IntSchema, reader, Sample),
            await AvroLogicalResolutionFixture.DefaultAsync(reader, Sample.ToString(CultureInfo.InvariantCulture)),
        ];
        var kind = utc ? DateTimeKind.Utc : DateTimeKind.Unspecified;
        var expected = new DateTime(DateTime.UnixEpoch.Ticks + (Sample * ticksPerUnit), kind);
        foreach (var value in values)
        {
            var actual = await Assert.That(value).IsTypeOf<DateTime>();
            await Assert.That(actual).IsEqualTo(expected);
            await Assert.That(actual.Kind).IsEqualTo(kind);
        }
    }

    /// <summary>Nanosecond values preserve the full signed range, including promoted ints and defaults.</summary>
    /// <param name="logical">Reader nanosecond annotation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("timestamp-nanos")]
    [Arguments("local-timestamp-nanos")]
    public async Task ResolvesNanoseconds(string logical)
    {
        var reader = Schema(logical);
        var direct = await AvroLogicalResolutionFixture.ValueAsync(LongSchema, reader, long.MinValue);
        var promoted = await AvroLogicalResolutionFixture.ValueAsync(IntSchema, reader, Sample);
        var fallback = await AvroLogicalResolutionFixture.DefaultAsync(reader, long.MaxValue.ToString(CultureInfo.InvariantCulture));
        await Assert.That(direct).IsEqualTo(new AvroNanoseconds(long.MinValue));
        await Assert.That(promoted).IsEqualTo(new AvroNanoseconds(Sample));
        await Assert.That(fallback).IsEqualTo(new AvroNanoseconds(long.MaxValue));
    }

    /// <summary>Reader annotations determine units even when the writer uses a different timestamp annotation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoresWriterTimestampAnnotation()
    {
        var actual = await AvroLogicalResolutionFixture.ValueAsync(Schema("timestamp-millis"), Schema("local-timestamp-micros"), (long)Sample);
        var timestamp = await Assert.That(actual).IsTypeOf<DateTime>();
        var expected = new DateTime(DateTime.UnixEpoch.Ticks + (Sample * TimeSpan.TicksPerMicrosecond), DateTimeKind.Unspecified);
        await Assert.That(timestamp).IsEqualTo(expected);
        await Assert.That(timestamp.Kind).IsEqualTo(DateTimeKind.Unspecified);
    }

    /// <summary>Out-of-range physical and default timestamps are rejected after resolution.</summary>
    /// <param name="logical">Reader timestamp annotation.</param>
    /// <param name="value">Out-of-range physical timestamp count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("timestamp-millis", long.MinValue)]
    [Arguments("timestamp-micros", long.MaxValue)]
    [Arguments("local-timestamp-millis", long.MinValue)]
    [Arguments("local-timestamp-micros", long.MaxValue)]
    public async Task RejectsOutOfRangeTimestamps(string logical, long value)
    {
        var reader = Schema(logical);
        await Assert.That(async () => await AvroLogicalResolutionFixture.ValueAsync(LongSchema, reader, value)).Throws<InvalidDataException>();
        await Assert.That(async () => await AvroLogicalResolutionFixture.DefaultAsync(reader, value.ToString(CultureInfo.InvariantCulture))).Throws<InvalidDataException>();
    }

    /// <summary>Builds a physical long with a logical annotation.</summary>
    /// <param name="logical">Logical type name.</param>
    /// <returns>Avro type schema JSON.</returns>
    private static string Schema(string logical) => $$"""{"type":"long","logicalType":"{{logical}}"}""";
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks calendar values after Avro reader schema resolution.</summary>
public sealed class AvroResolvedCalendarTests
{
    /// <summary>Reader date schema.</summary>
    private const string IntegerType = "\"int\"";

    /// <summary>Calendar date reader.</summary>
    private const string Date = """{"type":"int","logicalType":"date"}""";

    /// <summary>Reader millisecond clock schema.</summary>
    private const string Millis = """{"type":"int","logicalType":"time-millis"}""";

    /// <summary>Reader microsecond clock schema.</summary>
    private const string Micros = """{"type":"long","logicalType":"time-micros"}""";

    /// <summary>Converts physical epoch days into reader dates.</summary>
    /// <param name="days">Signed days from the epoch.</param>
    /// <param name="year">Expected year.</param>
    /// <param name="month">Expected month.</param>
    /// <param name="day">Expected day.</param>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    [Arguments(-1, 1969, 12, 31)]
    [Arguments(0, 1970, 1, 1)]
    [Arguments(1, 1970, 1, 2)]
    public async Task ResolvesDate(int days, int year, int month, int day)
    {
        var value = await AvroLogicalResolutionFixture.ValueAsync(IntegerType, Date, days);
        await Assert.That(value).IsEqualTo(new DateOnly(year, month, day));
    }

    /// <summary>Converts physical millisecond counts into exact clock times.</summary>
    /// <param name="milliseconds">Milliseconds from midnight.</param>
    /// <param name="ticks">Expected clock ticks.</param>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    [Arguments(0, 0L)]
    [Arguments(45_296_789, 452_967_890_000L)]
    public async Task ResolvesTimeMillis(int milliseconds, long ticks)
    {
        var value = await AvroLogicalResolutionFixture.ValueAsync(IntegerType, Millis, milliseconds);
        await Assert.That(value).IsEqualTo(new TimeOnly(ticks));
    }

    /// <summary>Promotes an integer before applying the reader's microsecond annotation.</summary>
    /// <param name="microseconds">Integer microseconds from midnight.</param>
    /// <param name="ticks">Expected clock ticks.</param>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    [Arguments(0, 0L)]
    [Arguments(1_234_567, 12_345_670L)]
    public async Task ResolvesPromotedTimeMicros(int microseconds, long ticks)
    {
        var value = await AvroLogicalResolutionFixture.ValueAsync(IntegerType, Micros, microseconds);
        await Assert.That(value).IsEqualTo(new TimeOnly(ticks));
    }

    /// <summary>Applies the reader date annotation to a missing-field default.</summary>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    public async Task ResolvesDateDefault()
    {
        var value = await AvroLogicalResolutionFixture.DefaultAsync(Date, "-1");
        await Assert.That(value).IsEqualTo(DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(-1));
    }

    /// <summary>Applies reader time annotations to missing-field defaults.</summary>
    /// <param name="schema">Reader clock type.</param>
    /// <param name="json">Physical default value as JSON.</param>
    /// <param name="ticks">Expected clock ticks.</param>
    /// <returns>Asynchronous test completion.</returns>
    [Test]
    [Arguments(Millis, "1234", 12_340_000L)]
    [Arguments(Micros, "86399999999", 863_999_999_990L)]
    public async Task ResolvesTimeDefault(string schema, string json, long ticks)
    {
        var value = await AvroLogicalResolutionFixture.DefaultAsync(schema, json);
        await Assert.That(value).IsEqualTo(new TimeOnly(ticks));
    }
}

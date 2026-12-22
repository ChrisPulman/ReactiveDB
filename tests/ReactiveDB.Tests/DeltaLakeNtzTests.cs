// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests Delta Lake timestamp without time zone partitions.</summary>
public sealed class DeltaLakeNtzTests
{
    /// <summary>Fixture data path.</summary>
    private const string DataPath = "a.parquet";

    /// <summary>Fixture partition column.</summary>
    private const string Partition = "p";

    /// <summary>Preserves the local calendar value and microsecond precision without assigning a time zone.</summary>
    /// <param name="value">The timestamp partition text.</param>
    /// <param name="microseconds">The expected fractional second in microseconds.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("2024-02-29 12:34:56", 0)]
    [Arguments("2024-02-29 12:34:56.1", 100_000)]
    [Arguments("2024-02-29 12:34:56.12", 120_000)]
    [Arguments("2024-02-29 12:34:56.123", 123_000)]
    [Arguments("2024-02-29 12:34:56.1234", 123_400)]
    [Arguments("2024-02-29 12:34:56.12345", 123_450)]
    [Arguments("2024-02-29 12:34:56.123456", 123_456)]
    public async Task GetPartitionValues_TimestampNtz_ReturnsUnspecifiedDateTime(string value, int microseconds)
    {
        const int year = 2024;
        const int month = 2;
        const int day = 29;
        const int hour = 12;
        const int minute = 34;
        const int second = 56;
        var snapshot = await DeltaLakeFixture.LoadNtzAsync(value);

        var parsed = await Assert.That(snapshot.GetPartitionValues(DataPath)[Partition]).IsTypeOf<DateTime>();
        var expected = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified)
            .AddTicks(microseconds * TimeSpan.TicksPerMicrosecond);
        await Assert.That(parsed).IsEqualTo(expected);
        await Assert.That(parsed.Kind).IsEqualTo(DateTimeKind.Unspecified);
    }

    /// <summary>Preserves the last microsecond without rolling into the next day.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreservesEndOfDay()
    {
        var snapshot = await DeltaLakeFixture.LoadNtzAsync("9999-12-31 23:59:59.999999");
        var parsed = await Assert.That(snapshot.GetPartitionValues(DataPath)[Partition]).IsTypeOf<DateTime>();
        await Assert.That(parsed).IsEqualTo(DateTime.MaxValue.AddTicks(1 - TimeSpan.TicksPerMicrosecond));
    }

    /// <summary>Treats null and empty timestamp partition values as null.</summary>
    /// <param name="value">The null or empty partition text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task GetPartitionValues_EmptyTimestampNtz_ReturnsNull(string? value)
    {
        var snapshot = await DeltaLakeFixture.LoadNtzAsync(value);

        await Assert.That(snapshot.GetPartitionValues(DataPath)[Partition]).IsNull();
    }
}

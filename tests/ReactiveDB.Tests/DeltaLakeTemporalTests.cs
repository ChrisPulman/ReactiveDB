// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests Delta Lake temporal partition values.</summary>
public sealed class DeltaLakeTemporalTests
{
    /// <summary>Fixture data path.</summary>
    private const string DataPath = "a.parquet";

    /// <summary>Reads a date partition as a DateOnly value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPartitionValues_Date_ReturnsDateOnly()
    {
        const int year = 2024;
        const int month = 2;
        const int day = 29;
        var snapshot = await DeltaLakeFixture.LoadAsync("date", "2024-02-29");

        var parsed = await Assert.That(snapshot.GetPartitionValues(DataPath)["p"]).IsTypeOf<DateOnly>();
        await Assert.That(parsed).IsEqualTo(new(year, month, day));
    }

    /// <summary>Reads an ISO timestamp with a UTC designator and microsecond precision.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPartitionValues_UtcTimestamp_ReturnsUtcDateTime()
    {
        const int year = 2024;
        const int month = 2;
        const int day = 29;
        const int hour = 12;
        const int minute = 34;
        const int second = 56;
        const int fractionalMicroseconds = 123_456;
        var snapshot = await DeltaLakeFixture.LoadAsync("timestamp", "2024-02-29T12:34:56.123456Z");

        var parsed = await Assert.That(snapshot.GetPartitionValues(DataPath)["p"]).IsTypeOf<DateTime>();
        var expected = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc)
            .AddTicks(fractionalMicroseconds * TimeSpan.TicksPerMicrosecond);
        await Assert.That(parsed).IsEqualTo(expected);
        await Assert.That(parsed.Kind).IsEqualTo(DateTimeKind.Utc);
    }

    /// <summary>Reads a space-separated timestamp without assigning a time zone.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPartitionValues_SpaceSeparatedTimestamp_ReturnsUnspecifiedDateTime()
    {
        const int year = 2024;
        const int month = 2;
        const int day = 29;
        const int hour = 12;
        const int minute = 34;
        const int second = 56;
        const int fractionalMicroseconds = 123_456;
        var snapshot = await DeltaLakeFixture.LoadAsync("timestamp", "2024-02-29 12:34:56.123456");

        var parsed = await Assert.That(snapshot.GetPartitionValues(DataPath)["p"]).IsTypeOf<DateTime>();
        var expected = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified)
            .AddTicks(fractionalMicroseconds * TimeSpan.TicksPerMicrosecond);
        await Assert.That(parsed).IsEqualTo(expected);
        await Assert.That(parsed.Kind).IsEqualTo(DateTimeKind.Unspecified);
    }

    /// <summary>Rejects malformed temporal partition values.</summary>
    /// <param name="type">The Delta Lake partition type.</param>
    /// <param name="value">The malformed partition value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("date", "2024-02-30")]
    [Arguments("date", "not-a-date")]
    [Arguments("timestamp", "2024-02-29T25:00:00Z")]
    [Arguments("timestamp", "not-a-timestamp")]
    public async Task GetPartitionValues_MalformedTemporalValue_ThrowsFormatException(string type, string value) =>
        await Assert.That(async () =>
        {
            var snapshot = await DeltaLakeFixture.LoadAsync(type, value);
            _ = snapshot.GetPartitionValues(DataPath)["p"];
        }).Throws<FormatException>();
}

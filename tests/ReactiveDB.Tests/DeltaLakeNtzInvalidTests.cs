// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests rejection of malformed Delta Lake timestamp without time zone partitions.</summary>
public sealed class DeltaLakeNtzInvalidTests
{
    /// <summary>Fixture data path.</summary>
    private const string DataPath = "a.parquet";

    /// <summary>Fixture partition column name.</summary>
    private const string PartitionColumn = "p";

    /// <summary>Rejects values outside the timestamp without time zone format or calendar range.</summary>
    /// <param name="value">The invalid partition value.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("2024-02-29 12:34:56.")]
    [Arguments("2024-02-29 12:34:56Z")]
    [Arguments("2024-02-29T12:34:56")]
    [Arguments("2024-02-29 12:34:56+00:00")]
    [Arguments("2024-02-29 12:34:56-05:30")]
    [Arguments("2024-02-29 12:34:60")]
    [Arguments(" 2024-02-29 12:34:56")]
    [Arguments("2024-02-29 12:34:56 ")]
    [Arguments("2024-02-29  12:34:56")]
    [Arguments("2024-02-29 12:34:56.1234567")]
    [Arguments("2023-02-29 12:34:56")]
    [Arguments("2024-02-30 12:34:56")]
    [Arguments("2024-13-01 12:34:56")]
    [Arguments("2024-02-29 24:00:00")]
    [Arguments("2024-02-29 12:60:00")]
    [Arguments("not-a-timestamp")]
    public async Task GetPartitionValues_InvalidTimestampNtz_ThrowsFormatException(string value) =>
        await Assert.That(async () =>
        {
            var snapshot = await DeltaLakeFixture.LoadNtzAsync(value);
            _ = snapshot.GetPartitionValues(DataPath)[PartitionColumn];
        }).Throws<FormatException>();
}

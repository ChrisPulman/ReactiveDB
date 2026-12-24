// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reader logical calendar bounds after physical resolution and default application.</summary>
public sealed class AvroResolvedLogicalValidationTests
{
    /// <summary>Rejects physical values outside the reader logical domain.</summary>
    /// <param name="logical">Reader annotation.</param>
    /// <param name="wide">Whether physical storage is long instead of int.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("date", false)]
    [Arguments("time-millis", false)]
    [Arguments("time-micros", true)]
    [Arguments("timestamp-millis", true)]
    [Arguments("timestamp-micros", true)]
    [Arguments("local-timestamp-millis", true)]
    [Arguments("local-timestamp-micros", true)]
    public async Task PhysicalOutOfRangeValuesAreRejected(string logical, bool wide)
    {
        var primitive = wide ? "long" : "int";
        var value = wide ? (object)long.MaxValue : int.MaxValue;
        var reader = $$"""{"type":"{{primitive}}","logicalType":"{{logical}}"}""";
        await Assert.That(async () => await AvroLogicalResolutionFixture.ValueAsync($"\"{primitive}\"", reader, value)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid calendar defaults after inserting missing reader fields.</summary>
    /// <param name="reader">Reader field declaration.</param>
    /// <param name="json">Out-of-range default.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("""{"type":"int","logicalType":"date"}""", "2147483647")]
    [Arguments("""{"type":"int","logicalType":"time-millis"}""", "86400000")]
    [Arguments("""{"type":"long","logicalType":"time-micros"}""", "86400000000")]
    [Arguments("""{"type":"long","logicalType":"timestamp-millis"}""", "9223372036854775807")]
    [Arguments("""{"type":"long","logicalType":"local-timestamp-micros"}""", "9223372036854775807")]
    public async Task OutOfRangeDefaultsAreRejected(string reader, string json) =>
        await Assert.That(async () => await AvroLogicalResolutionFixture.DefaultAsync(reader, json)).Throws<InvalidDataException>();

    /// <summary>Applies logical calendar mapping to valid physical defaults.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ValidDefaultsBecomeLogicalValues()
    {
        var date = await AvroLogicalResolutionFixture.DefaultAsync("""{"type":"int","logicalType":"date"}""", "1");
        var time = await AvroLogicalResolutionFixture.DefaultAsync("""{"type":"long","logicalType":"time-micros"}""", "1");
        var timestamp = await AvroLogicalResolutionFixture.DefaultAsync("""{"type":"long","logicalType":"timestamp-millis"}""", "0");
        var local = await AvroLogicalResolutionFixture.DefaultAsync("""{"type":"long","logicalType":"local-timestamp-millis"}""", "0");
        var expectedDate = DateOnly.Parse("1970-01-02", System.Globalization.CultureInfo.InvariantCulture);
        const long microsecondTicks = 10;
        await Assert.That(date).IsEqualTo((object)expectedDate);
        await Assert.That(time).IsEqualTo((object)new TimeOnly(microsecondTicks));
        await Assert.That(timestamp).IsEqualTo((object)DateTime.UnixEpoch);
        await Assert.That(local).IsEqualTo((object)DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Unspecified));
    }
}

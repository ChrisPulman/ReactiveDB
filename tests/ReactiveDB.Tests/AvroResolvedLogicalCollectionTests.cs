// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks reader logical conversion recursively follows collection resolution and defaults.</summary>
public sealed class AvroResolvedLogicalCollectionTests
{
    /// <summary>Map entry key.</summary>
    private const string Key = "entry";

    /// <summary>Unix epoch calendar date.</summary>
    private static readonly DateOnly EpochDay = new(1970, 1, 1);

    /// <summary>Decodes nullable logical dates inside array items.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArrayDatesPreserveNullElements()
    {
        const string writer = "{\"type\":\"array\",\"items\":[\"null\",\"int\"]}";
        const string reader = "{\"type\":\"array\",\"items\":[\"null\",{\"type\":\"int\",\"logicalType\":\"date\"}]}";
        object?[] input = [0, null, 1];
        var result = (IList)(await AvroLogicalResolutionFixture.ValueAsync(writer, reader, input))!;
        await Assert.That(result.Count).IsEqualTo(input.Length);
        await Assert.That(result[0]).IsEqualTo(EpochDay);
        await Assert.That(result[1]).IsNull();
        await Assert.That(result[2]).IsEqualTo(EpochDay.AddDays(1));
    }

    /// <summary>Promotes physical integer map values before applying the reader nanos annotation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MapPromotionPrecedesNanosConversion()
    {
        const string writer = "{\"type\":\"map\",\"values\":\"int\"}";
        const string reader = "{\"type\":\"map\",\"values\":{\"type\":\"long\",\"logicalType\":\"timestamp-nanos\"}}";
        var input = new Dictionary<string, object?> { [Key] = -1 };
        var result = (IReadOnlyDictionary<string, object?>)(await AvroLogicalResolutionFixture.ValueAsync(writer, reader, input))!;
        await Assert.That(result[Key]).IsEqualTo(new AvroNanoseconds(-1));
    }

    /// <summary>Converts nested map arrays after integer-to-long promotion for microsecond times.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedMapArraysPromoteAndConvert()
    {
        const string writer = "{\"type\":\"map\",\"values\":{\"type\":\"array\",\"items\":\"int\"}}";
        const string reader = "{\"type\":\"map\",\"values\":{\"type\":\"array\",\"items\":{\"type\":\"long\",\"logicalType\":\"time-micros\"}}}";
        var input = new Dictionary<string, object?> { [Key] = new object?[] { 0, 1 } };
        var result = (IReadOnlyDictionary<string, object?>)(await AvroLogicalResolutionFixture.ValueAsync(writer, reader, input))!;
        var values = (IList)result[Key]!;
        const long microsecondTicks = 10;
        await Assert.That(values[0]).IsEqualTo(TimeOnly.MinValue);
        await Assert.That(values[1]).IsEqualTo(new TimeOnly(microsecondTicks));
    }

    /// <summary>Reader defaults receive logical conversion inside both array and map containers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedDefaultsReceiveLogicalTypes()
    {
        const string reader = "{\"type\":\"array\",\"items\":{\"type\":\"map\",\"values\":{\"type\":\"int\",\"logicalType\":\"date\"}}}";
        var result = (IList)(await AvroLogicalResolutionFixture.DefaultAsync(reader, "[{\"entry\":0},{}]"))!;
        var first = (IReadOnlyDictionary<string, object?>)result[0]!;
        await Assert.That(first[Key]).IsEqualTo(EpochDay);
        await Assert.That(((IReadOnlyDictionary<string, object?>)result[1]!).Count).IsEqualTo(0);
    }
}

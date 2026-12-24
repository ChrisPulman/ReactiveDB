// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks recursive collection resolution and collection reader-union selection.</summary>
public sealed class AvroCollectionResolutionTests
{
    /// <summary>Nested collection key.</summary>
    private const string Key = "entry";

    /// <summary>Expected numeric datum.</summary>
    private const int Datum = 7;

    /// <summary>Promotes map values recursively inside an array without losing empty containers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArrayOfMapsPromotesValues()
    {
        const string writer = "{\"type\":\"array\",\"items\":{\"type\":\"map\",\"values\":\"int\"}}";
        const string reader = "{\"type\":\"array\",\"items\":{\"type\":\"map\",\"values\":\"long\"}}";
        object?[] input = [new Dictionary<string, object?> { [Key] = Datum }, new Dictionary<string, object?>()];
        var result = (IList)(await AvroResolutionFixture.ValueAsync(writer, reader, input))!;
        const int count = 2;
        await Assert.That(result.Count).IsEqualTo(count);
        var first = (IReadOnlyDictionary<string, object?>)result[0]!;
        await Assert.That(first[Key]).IsEqualTo((long)Datum);
        await Assert.That(((IReadOnlyDictionary<string, object?>)result[1]!).Count).IsEqualTo(0);
    }

    /// <summary>Promotes array elements inside map values and preserves empty arrays.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MapOfArraysPromotesElements()
    {
        const string writer = "{\"type\":\"map\",\"values\":{\"type\":\"array\",\"items\":\"int\"}}";
        const string reader = "{\"type\":\"map\",\"values\":{\"type\":\"array\",\"items\":\"double\"}}";
        var input = new Dictionary<string, object?> { [Key] = new object?[] { Datum }, ["empty"] = Array.Empty<object?>() };
        var result = (IReadOnlyDictionary<string, object?>)(await AvroResolutionFixture.ValueAsync(writer, reader, input))!;
        await Assert.That(((IList)result[Key]!)[0]).IsEqualTo((double)Datum);
        await Assert.That(((IList)result["empty"]!).Count).IsEqualTo(0);
    }

    /// <summary>A reader union selects its compatible collection branch and recursively promotes its children.</summary>
    /// <param name="array">Whether the writer is an array rather than a map.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReaderUnionChoosesMatchingCollection(bool array)
    {
        const string arrayWriter = "{\"type\":\"array\",\"items\":\"int\"}";
        const string mapWriter = "{\"type\":\"map\",\"values\":\"int\"}";
        const string arrayReader = "[{\"type\":\"map\",\"values\":\"long\"},{\"type\":\"array\",\"items\":\"long\"}]";
        const string mapReader = "[{\"type\":\"array\",\"items\":\"long\"},{\"type\":\"map\",\"values\":\"long\"}]";
        object input = array ? new object?[] { Datum } : new Dictionary<string, object?> { [Key] = Datum };
        var resolved = await AvroResolutionFixture.ValueAsync(array ? arrayWriter : mapWriter, array ? arrayReader : mapReader, input);
        var tagged = (AvroUnion)resolved!;
        await Assert.That(tagged.BranchIndex).IsEqualTo(1);
        var value = array ? ((IList)tagged.Value!)[0] : ((IReadOnlyDictionary<string, object?>)tagged.Value!)[Key];
        await Assert.That(value).IsEqualTo((long)Datum);
    }
}

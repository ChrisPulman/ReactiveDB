// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit Avro union tags inside collections and collection-valued branches.</summary>
public sealed class AvroUnionCollectionsTests
{
    /// <summary>Fixture integer value.</summary>
    private const int Value = 7;

    /// <summary>Null branch ordinal in item unions.</summary>
    private const int NullBranch = 2;

    /// <summary>General union used as a collection child.</summary>
    private const string ItemUnion = "[\"int\",\"string\",\"null\"]";

    /// <summary>Arrays decode explicit tags for every item, including null branches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArrayItemsRetainIndependentTags()
    {
        const string field = $"{{\"type\":\"array\",\"items\":{ItemUnion}}}";
        byte[] wire = [6, 0, 14, 2, 2, 120, 4, 0];
        await using var stream = AvroFixture.Open(field, wire);
        var row = await AvroFile.ReadAsync(stream).SingleAsync();
        var items = (object?[])row["v"]!;
        const int count = 3;
        await Assert.That(items.Length).IsEqualTo(count);
        await Assert.That(items[0]).IsEqualTo(new AvroUnion(0, Value));
        await Assert.That(items[1]).IsEqualTo(new AvroUnion(1, "x"));
        await Assert.That(items[NullBranch]).IsEqualTo(new AvroUnion(NullBranch, null));
        await RoundTripAsync(field, items);
    }

    /// <summary>Maps decode union wrappers for each value independently.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MapValuesRetainIndependentTags()
    {
        const string field = $"{{\"type\":\"map\",\"values\":{ItemUnion}}}";
        byte[] wire = [4, 2, 97, 0, 14, 2, 98, 2, 2, 120, 0];
        await using var stream = AvroFixture.Open(field, wire);
        var row = await AvroFile.ReadAsync(stream).SingleAsync();
        var map = (IReadOnlyDictionary<string, object?>)row["v"]!;
        await Assert.That(map["a"]).IsEqualTo(new AvroUnion(0, Value));
        await Assert.That(map["b"]).IsEqualTo(new AvroUnion(1, "x"));
        await RoundTripAsync(field, map);
    }

    /// <summary>Union branches may carry complete arrays and maps without losing the branch ordinal.</summary>
    /// <param name="mapBranch">Whether the selected branch contains a map.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CollectionValuedBranchesRoundTrip(bool mapBranch)
    {
        const string field = "[\"null\",{\"type\":\"array\",\"items\":\"int\"},{\"type\":\"map\",\"values\":\"int\"}]";
        object value = mapBranch ? new Dictionary<string, object?> { ["x"] = Value } : new object?[] { Value };
        await RoundTripAsync(field, new AvroUnion(mapBranch ? NullBranch : 1, value));
    }

    /// <summary>Writes and reads collection values twice while preserving selected branch tags.</summary>
    /// <param name="field">Field schema.</param>
    /// <param name="value">Tagged or collection value.</param>
    /// <returns>Test completion.</returns>
    private static async Task RoundTripAsync(string field, object value)
    {
        var schema = $"{{\"type\":\"record\",\"name\":\"sample\",\"fields\":[{{\"name\":\"v\",\"type\":{field}}}]}}";
        IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?> { ["v"] = value }];
        await using var first = new MemoryStream();
        await AvroFile.WriteAsync(first, schema, input.ToAsyncEnumerable(), cancellationToken: CancellationToken.None);
        first.Position = 0;
        var rows = await AvroFile.ReadAsync(first).ToArrayAsync();
        await using var second = new MemoryStream();
        await AvroFile.WriteAsync(second, schema, rows.ToAsyncEnumerable(), cancellationToken: CancellationToken.None);
        second.Position = 0;
        var recovered = await AvroFile.ReadAsync(second).SingleAsync();
        if (value is AvroUnion expected)
        {
            var actual = await Assert.That(recovered["v"]).IsTypeOf<AvroUnion>();
            await Assert.That(actual.BranchIndex).IsEqualTo(expected.BranchIndex);
            await Assert.That(actual.Value).IsNotNull();
            if (actual.Value is object?[] array)
            {
                await Assert.That(array[0]).IsEqualTo(Value);
            }
            else
            {
                var map = (IReadOnlyDictionary<string, object?>)actual.Value!;
                await Assert.That(map["x"]).IsEqualTo(Value);
            }
        }
        else
        {
            await Assert.That(recovered["v"]).IsNotNull();
        }
    }
}

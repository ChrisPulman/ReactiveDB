// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Avro named recursive reader resolution promotes nested record values.</summary>
public sealed class AvroRecursiveResolutionTests
{
    /// <summary>The record numeric field.</summary>
    private const string Number = "n";

    /// <summary>The nested self-reference field.</summary>
    private const string Next = "next";

    /// <summary>The forward mutual-reference field.</summary>
    private const string Branch = "b";

    /// <summary>The second node numeric payload.</summary>
    private const int Two = 2;

    /// <summary>The final node numeric payload.</summary>
    private const int Three = 3;

    /// <summary>A self-reference resolves to the same reader record and promotes every populated node.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelfRecursiveRecordPromotesAtEveryDepth()
    {
        const string writer = """
            {"type":"record","name":"Node","fields":[{"name":"n","type":"int"},{"name":"next","type":["null","Node"]}]}
            """;
        const string reader = """
            {"type":"record","name":"Node","fields":[{"name":"n","type":"double"},{"name":"next","type":["null","Node"]}]}
            """;
        IReadOnlyDictionary<string, object?> tail = new Dictionary<string, object?> { [Number] = Three, [Next] = null };
        IReadOnlyDictionary<string, object?> middle = new Dictionary<string, object?> { [Number] = Two, [Next] = tail };
        IReadOnlyDictionary<string, object?> root = new Dictionary<string, object?> { [Number] = 1, [Next] = middle };
        var resolved = await AvroResolutionFixture.ResolveAsync(writer, reader, root);
        await Assert.That(resolved[Number]).IsEqualTo(1D);
        var second = (IReadOnlyDictionary<string, object?>)resolved[Next]!;
        await Assert.That(second[Number]).IsEqualTo((double)Two);
        var last = (IReadOnlyDictionary<string, object?>)second[Next]!;
        await Assert.That(last[Number]).IsEqualTo((double)Three);
        await Assert.That(last[Next]).IsNull();
    }

    /// <summary>Mutually recursive records retain distinct reader promotions when a branch returns to its enclosing record.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MutuallyRecursiveRecordsPromoteDistinctFields()
    {
        const string writer = """
            {"type":"record","name":"A","fields":[{"name":"n","type":"int"},{"name":"b","type":["null",
            {"type":"record","name":"B","fields":[{"name":"n","type":"int"},{"name":"a","type":["null","A"]}]}]}]}
            """;
        const string reader = """
            {"type":"record","name":"A","fields":[{"name":"n","type":"long"},{"name":"b","type":["null",
            {"type":"record","name":"B","fields":[{"name":"n","type":"double"},{"name":"a","type":["null","A"]}]}]}]}
            """;
        IReadOnlyDictionary<string, object?> finalA = new Dictionary<string, object?> { [Number] = Three, [Branch] = null };
        IReadOnlyDictionary<string, object?> b = new Dictionary<string, object?> { [Number] = Two, ["a"] = finalA };
        IReadOnlyDictionary<string, object?> firstA = new Dictionary<string, object?> { [Number] = 1, [Branch] = b };
        var resolved = await AvroResolutionFixture.ResolveAsync(writer, reader, firstA);
        await Assert.That(resolved[Number]).IsEqualTo(1L);
        var second = (IReadOnlyDictionary<string, object?>)resolved[Branch]!;
        await Assert.That(second[Number]).IsEqualTo((double)Two);
        var last = (IReadOnlyDictionary<string, object?>)second["a"]!;
        await Assert.That(last[Number]).IsEqualTo((long)Three);
        await Assert.That(last[Branch]).IsNull();
    }
}

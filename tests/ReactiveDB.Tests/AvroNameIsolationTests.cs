// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests isolation of named schemas between Avro container readers.</summary>
public sealed class AvroNameIsolationTests
{
    /// <summary>The nested record field name.</summary>
    private const string ValueField = "value";

    /// <summary>The integer value in the first block.</summary>
    private const int FirstValue = 7;

    /// <summary>The integer value in the second block.</summary>
    private const int SecondValue = 8;

    /// <summary>Interleaved readers resolve the same full name within their own schemas across blocks.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadAsync_InterleavedConflictingNames_UsesEachReadersSchema()
    {
        const string intSchema = """{"type":"record","name":"IntRoot","fields":[{"name":"first","type":{"type":"record","name":"Shared","namespace":"isolation","fields":[{"name":"value","type":"int"}]}},{"name":"second","type":"isolation.Shared"}]}""";
        const string stringSchema = """{"type":"record","name":"StringRoot","fields":[{"name":"first","type":{"type":"record","name":"Shared","namespace":"isolation","fields":[{"name":"value","type":"string"}]}},{"name":"second","type":"isolation.Shared"}]}""";
        await using var intStream = new MemoryStream();
        await using var stringStream = new MemoryStream();
        await AvroFile.WriteAsync(intStream, intSchema, Rows(FirstValue, SecondValue), false, 1, CancellationToken.None);
        await AvroFile.WriteAsync(stringStream, stringSchema, Rows("alpha", "beta"), false, 1, CancellationToken.None);
        intStream.Position = 0;
        stringStream.Position = 0;

        await using var ints = AvroFile.ReadAsync(intStream).GetAsyncEnumerator();
        await using var strings = AvroFile.ReadAsync(stringStream).GetAsyncEnumerator();
        await Assert.That(await ints.MoveNextAsync()).IsTrue();
        await Assert.That(await strings.MoveNextAsync()).IsTrue();
        await AssertValues(ints.Current, FirstValue);
        await AssertValues(strings.Current, "alpha");
        await Assert.That(await ints.MoveNextAsync()).IsTrue();
        await Assert.That(await strings.MoveNextAsync()).IsTrue();
        await AssertValues(ints.Current, SecondValue);
        await AssertValues(strings.Current, "beta");
        await Assert.That(await ints.MoveNextAsync()).IsFalse();
        await Assert.That(await strings.MoveNextAsync()).IsFalse();
    }

    /// <summary>Produces records with both a definition and a reference to the same named type.</summary>
    /// <param name="first">Value in the first block.</param>
    /// <param name="second">Value in the second block.</param>
    /// <returns>The asynchronous record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(object first, object second)
    {
        await Task.CompletedTask;
        foreach (var value in new[] { first, second })
        {
            var item = new Dictionary<string, object?> { [ValueField] = value };
            yield return new Dictionary<string, object?> { ["first"] = item, ["second"] = item };
        }
    }

    /// <summary>Checks both the inline definition and the named reference in a decoded record.</summary>
    /// <param name="row">The decoded record.</param>
    /// <param name="expected">The expected value in each nested record.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertValues(IReadOnlyDictionary<string, object?> row, object expected)
    {
        var first = (IReadOnlyDictionary<string, object?>)row["first"]!;
        var second = (IReadOnlyDictionary<string, object?>)row["second"]!;
        await Assert.That(first[ValueField]).IsEqualTo(expected);
        await Assert.That(second[ValueField]).IsEqualTo(expected);
    }
}

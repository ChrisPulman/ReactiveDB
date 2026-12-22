// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Nested Avro writer round trips and invalid input checks.</summary>
public sealed class AvroNestedWriterTests
{
    /// <summary>Pair Count.</summary>
    private const int PairCount = 2;

    /// <summary>Child Name.</summary>
    private const string ChildName = "child";

    /// <summary>Nested list field.</summary>
    private const string ItemsName = "items";

    /// <summary>Nested sample.</summary>
    private static readonly object?[] SampleItems = [null, "value"];

    /// <summary>Round trips nested records and nullable arrays.</summary>
    /// <param name="nullFirst">Whether null is the first union branch.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTrips(bool nullFirst)
    {
        var union = nullFirst ? "[\"null\",\"string\"]" : "[\"string\",\"null\"]";
        var schema = "{\"type\":\"record\",\"name\":\"Root\",\"fields\":[{\"name\":\"child\",\"type\":{\"type\":\"record\",\"name\":\"Child\",\"fields\":[{\"name\":\"items\",\"type\":{\"type\":\"array\",\"items\":" + union + "}}]}}]}";
        using var cancellation = new CancellationTokenSource();
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, Records(SampleItems, cancellation.Token), cancellationToken: cancellation.Token);
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream, cancellation.Token).ToArrayAsync(cancellation.Token);
        await Assert.That(rows.Length).IsEqualTo(PairCount);
        var empty = (IReadOnlyDictionary<string, object?>)rows[0][ChildName]!;
        var populated = (IReadOnlyDictionary<string, object?>)rows[1][ChildName]!;
        await Assert.That(((object?[])empty[ItemsName]!).Length).IsEqualTo(0);
        var items = (object?[])populated[ItemsName]!;
        await Assert.That(items.Length).IsEqualTo(PairCount);
        await Assert.That(items[0]).IsNull();
        await Assert.That(items[1]).IsEqualTo("value");
    }

    /// <summary>Rejects incompatible nested values.</summary>
    /// <param name="scenario">The invalid scenario.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task RejectsInvalidValues(int scenario)
    {
        const string schema = "{\"type\":\"record\",\"name\":\"Root\",\"fields\":[{\"name\":\"child\",\"type\":{\"type\":\"record\",\"name\":\"Child\",\"fields\":[{\"name\":\"items\",\"type\":{\"type\":\"array\",\"items\":\"int\"}}]}}]}";
        object child = scenario switch
        {
            0 => "invalid record",
            1 => new Dictionary<string, object?> { [ItemsName] = "invalid array" },
            PairCount => new Dictionary<string, object?>(),
            _ => new Dictionary<string, object?> { [ItemsName] = new object?[1_000_001] },
        };
        using var cancellation = new CancellationTokenSource();
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, schema, InvalidRecord(child, cancellation.Token), cancellationToken: cancellation.Token)).Throws<InvalidDataException>();
    }

    /// <summary>Provides nested round trip records.</summary>
    /// <param name="items">Populated array values.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Fixture records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(object?[] items, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        cancellationToken.ThrowIfCancellationRequested();
        yield return new Dictionary<string, object?> { [ChildName] = new Dictionary<string, object?> { [ItemsName] = Array.Empty<object?>() } };
        yield return new Dictionary<string, object?> { [ChildName] = new Dictionary<string, object?> { [ItemsName] = items } };
    }

    /// <summary>Provides an invalid nested record.</summary>
    /// <param name="child">Nested value.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The invalid fixture.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> InvalidRecord(
        object child,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        cancellationToken.ThrowIfCancellationRequested();
        yield return new Dictionary<string, object?> { [ChildName] = child };
    }
}

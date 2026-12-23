// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks map descriptor and writer validation.</summary>
public sealed class ArrowMapGuardTests
{
    /// <summary>The map column name.</summary>
    private const string Column = "map";

    /// <summary>A valid map key.</summary>
    private const string Key = "key";

    /// <summary>A valid integer map value and an invalid string key.</summary>
    private const int Number = 42;

    /// <summary>An invalid integer map value.</summary>
    private const string WrongValue = "wrong";

    /// <summary>Rejects missing descriptors and a null-only key descriptor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task FactoryRejectsInvalidDescriptors()
    {
        var key = ArrowNestedType.Scalar(typeof(string));
        var value = ArrowNestedType.Scalar(typeof(int));
        var nullKey = ArrowNestedType.Scalar(typeof(DBNull));

        await Assert.That(() => ArrowNestedType.Map(null!, value)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowNestedType.Map(key, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => ArrowNestedType.Map(nullKey, value)).Throws<ArgumentException>();
    }

    /// <summary>Rejects map entries with null keys or values that conflict with their descriptors.</summary>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WriterRejectsInvalidEntries(bool compressed)
    {
        KeyValuePair<object, object?>[] nullKey = [new(null!, Number)];
        KeyValuePair<object, object?>[] wrongKey = [new(Number, Number)];
        KeyValuePair<object, object?>[] wrongValue = [new(Key, WrongValue)];

        await AssertInvalidValueAsync(nullKey, compressed);
        await AssertInvalidValueAsync(wrongKey, compressed);
        await AssertInvalidValueAsync(wrongValue, compressed);
    }

    /// <summary>Rejects values that do not use the map entry array representation.</summary>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WriterRejectsInvalidRepresentation(bool compressed)
    {
        await AssertInvalidValueAsync(Number, compressed);
        await AssertInvalidValueAsync(new Dictionary<string, object?> { [Key] = Number }, compressed);
    }

    /// <summary>Writes an invalid map and verifies that the writer rejects it.</summary>
    /// <param name="value">Invalid map value.</param>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertInvalidValueAsync(object value, bool compressed)
    {
        var type = ArrowNestedType.Map(ArrowNestedType.Scalar(typeof(string)), ArrowNestedType.Scalar(typeof(int)));
        var schema = new Dictionary<string, ArrowNestedType> { [Column] = type };
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Column] = value }];
        await using var destination = new MemoryStream();

        await Assert.That(async () =>
        {
            if (compressed)
            {
                await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, ArrowIpcCompression.Lz4, destination, CancellationToken.None);
            }
            else
            {
                await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, destination, CancellationToken.None);
            }
        }).Throws<ArgumentException>();
    }
}

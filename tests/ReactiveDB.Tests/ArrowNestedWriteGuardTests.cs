// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies nested Arrow stream writer argument and value validation.</summary>
public sealed class ArrowNestedWriteGuardTests
{
    /// <summary>Name of the test column and nested field.</summary>
    private const string Value = "value";

    /// <summary>Required number of elements in a fixed-size list.</summary>
    private const int FixedSize = 2;

    /// <summary>An example integer value.</summary>
    private const int Number = 42;

    /// <summary>A scalar that does not match an integer descriptor.</summary>
    private const string Wrong = "wrong";

    /// <summary>Levels in a shared binary tree with 65,535 nodes.</summary>
    private const int TreeLevels = 15;

    /// <summary>A compression value outside the supported enumeration.</summary>
    private const ArrowIpcCompression InvalidCompression = (ArrowIpcCompression)(-1);

    /// <summary>A typed array, which is not a nested object array.</summary>
    private static readonly int[] TypedArray = [Number];

    /// <summary>A list with one incorrect scalar.</summary>
    private static readonly object?[] WrongElement = [Wrong];

    /// <summary>A fixed list shorter than its descriptor.</summary>
    private static readonly object?[] ShortList = [Number];

    /// <summary>A fixed list longer than its descriptor.</summary>
    private static readonly object?[] LongList = [Number, Number, Number];

    /// <summary>A fixed list containing an incorrect scalar.</summary>
    private static readonly object?[] MixedList = [Number, Wrong];

    /// <summary>Rejects missing arguments in both nested writer overloads.</summary>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsNullArguments(bool compressed)
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var schema = Schema(ArrowNestedType.List(ArrowNestedType.Scalar(typeof(int))));
        await using var destination = new MemoryStream();
        await Assert.That(async () => await WriteAsync(null!, schema, destination, compressed)).Throws<ArgumentNullException>();
        await Assert.That(async () => await WriteAsync(rows, null!, destination, compressed)).Throws<ArgumentNullException>();
        await Assert.That(async () => await WriteAsync(rows, schema, null!, compressed)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects a destination that cannot be written.</summary>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsUnwritableDestination(bool compressed)
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var schema = Schema(ArrowNestedType.List(ArrowNestedType.Scalar(typeof(int))));
        await using var destination = new MemoryStream([], false);
        await Assert.That(async () => await WriteAsync(rows, schema, destination, compressed)).Throws<ArgumentException>();
    }

    /// <summary>Writes an empty nested file with its schema intact.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WritesEmptyFile()
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var schema = Schema(ArrowNestedType.List(ArrowNestedType.Scalar(typeof(int))));
        await using var stream = new MemoryStream();
        var count = await ArrowIpc.WriteNestedFileAsync(rows, schema, stream, CancellationToken.None);
        await Assert.That(count).IsEqualTo(0L);
        stream.Position = 0;
        var decoded = await ArrowIpc.ReadFileAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(decoded).IsEmpty();
    }

    /// <summary>Rejects invalid schema entries and an empty schema.</summary>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsInvalidSchemas(bool compressed)
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var empty = new Dictionary<string, ArrowNestedType>();
        var emptyName = new Dictionary<string, ArrowNestedType> { [string.Empty] = ArrowNestedType.Scalar(typeof(int)) };
        var nullType = new Dictionary<string, ArrowNestedType> { [Value] = null! };
        await using var destination = new MemoryStream();
        await Assert.That(async () => await WriteAsync(rows, empty, destination, compressed)).Throws<ArgumentException>();
        await Assert.That(async () => await WriteAsync(rows, emptyName, destination, compressed)).Throws<ArgumentException>();
        await Assert.That(async () => await WriteAsync(rows, nullType, destination, compressed)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects unsupported compression values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsInvalidCompression()
    {
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var schema = Schema(ArrowNestedType.Scalar(typeof(int)));
        await using var destination = new MemoryStream();
        await Assert.That(async () => await ArrowIpc.WriteNestedStreamAsync(rows, schema, InvalidCompression, destination, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects a schema whose combined columns exceed the node limit.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsCombinedSchemaOverNodeLimit()
    {
        var tree = ArrowNestedType.Scalar(typeof(int));
        for (var level = 0; level < TreeLevels; level++)
        {
            tree = ArrowNestedType.Struct(new Dictionary<string, ArrowNestedType> { ["left"] = tree, ["right"] = tree });
        }

        var schema = new Dictionary<string, ArrowNestedType> { ["first"] = tree, ["second"] = tree };
        var rows = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        await using var destination = new MemoryStream();
        await Assert.That(async () => await WriteAsync(rows, schema, destination, false)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a null fixed-list parent whose child count exceeds writable limits.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsHugeNullFixedList()
    {
        var type = ArrowNestedType.FixedSizeList(ArrowNestedType.Scalar(typeof(int)), int.MaxValue);
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Value] = null }];
        await using var destination = new MemoryStream();
        await Assert.That(async () => await WriteAsync(rows.ToAsyncEnumerable(), Schema(type), destination, false)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a null input row.</summary>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsNullRow(bool compressed)
    {
        IReadOnlyDictionary<string, object?>[] rows = [null!];
        var schema = Schema(ArrowNestedType.List(ArrowNestedType.Scalar(typeof(int))));
        await using var destination = new MemoryStream();
        await Assert.That(async () => await WriteAsync(rows.ToAsyncEnumerable(), schema, destination, compressed)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects list values with an invalid representation or element type.</summary>
    /// <param name="large">Whether the field uses large offsets.</param>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task RejectsInvalidListValues(bool large, bool compressed)
    {
        var scalar = ArrowNestedType.Scalar(typeof(int));
        var type = large ? ArrowNestedType.LargeList(scalar) : ArrowNestedType.List(scalar);
        await AssertInvalidValueAsync(type, Number, compressed);
        await AssertInvalidValueAsync(type, TypedArray, compressed);
        await AssertInvalidValueAsync(type, WrongElement, compressed);
    }

    /// <summary>Rejects fixed-size lists with the wrong length or invalid elements.</summary>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsInvalidFixedSizeLists(bool compressed)
    {
        var type = ArrowNestedType.FixedSizeList(ArrowNestedType.Scalar(typeof(int)), FixedSize);
        await AssertInvalidValueAsync(type, Array.Empty<object?>(), compressed);
        await AssertInvalidValueAsync(type, ShortList, compressed);
        await AssertInvalidValueAsync(type, LongList, compressed);
        await AssertInvalidValueAsync(type, MixedList, compressed);
    }

    /// <summary>Rejects malformed structs and invalid values in their descendants.</summary>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RejectsInvalidNestedStructValues(bool compressed)
    {
        var list = ArrowNestedType.FixedSizeList(ArrowNestedType.Scalar(typeof(int)), FixedSize);
        var type = ArrowNestedType.Struct(Schema(list));
        await AssertInvalidValueAsync(type, ShortList, compressed);
        await AssertInvalidValueAsync(type, new Dictionary<string, object?> { [Value] = ShortList }, compressed);
        await AssertInvalidValueAsync(type, new Dictionary<string, object?> { [Value] = MixedList }, compressed);
    }

    /// <summary>Writes an invalid value and checks that validation rejects it.</summary>
    /// <param name="type">Column descriptor.</param>
    /// <param name="value">Invalid value.</param>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertInvalidValueAsync(ArrowNestedType type, object value, bool compressed)
    {
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Value] = value }];
        await using var destination = new MemoryStream();
        await Assert.That(async () => await WriteAsync(rows.ToAsyncEnumerable(), Schema(type), destination, compressed)).Throws<ArgumentException>();
    }

    /// <summary>Creates a single-field nested schema.</summary>
    /// <param name="type">Field descriptor.</param>
    /// <returns>Schema containing the field.</returns>
    private static Dictionary<string, ArrowNestedType> Schema(ArrowNestedType type) => new() { [Value] = type };

    /// <summary>Invokes the selected nested stream overload.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Column descriptors.</param>
    /// <param name="destination">Output stream.</param>
    /// <param name="compressed">Whether to use the compression overload.</param>
    /// <returns>Number of rows written.</returns>
    private static ValueTask<long> WriteAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows, IReadOnlyDictionary<string, ArrowNestedType> schema, Stream destination, bool compressed) =>
        compressed
            ? ArrowIpc.WriteNestedStreamAsync(rows, schema, ArrowIpcCompression.Lz4, destination, CancellationToken.None)
            : ArrowIpc.WriteNestedStreamAsync(rows, schema, destination, CancellationToken.None);
}

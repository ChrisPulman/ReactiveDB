// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Boundary contracts for stable identifier projections.</summary>
public sealed class ParquetIdentifierBoundaryTests
{
    /// <summary>Fixture child id.</summary>
    private const int ChildId = 2;

    /// <summary>Fixture requested id.</summary>
    private const int RequestedId = 3;

    /// <summary>Fixture payload.</summary>
    private const int Payload = 42;

    /// <summary>Fixture unknown id.</summary>
    private const int UnknownId = 999;

    /// <summary>Fixture label for items.</summary>
    private const string ItemsName = "items";

    /// <summary>Null arguments fail before enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNullArguments()
    {
        await using var stream = new MemoryStream();
        await Assert.That(static () => Parquet.ReadByFieldIdAsync(null!, new Dictionary<string, int>(), default)).Throws<ArgumentNullException>();
        await Assert.That(() => Parquet.ReadByFieldIdAsync(stream, null!, default)).Throws<ArgumentNullException>();
    }

    /// <summary>Empty output names fail before file access.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsEmptyAliases()
    {
        await using var stream = new MemoryStream();
        await Assert.That(() => Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { [string.Empty] = 1 }, default)).Throws<ArgumentException>();
    }

    /// <summary>Unreadable and nonseekable sources fail before enumeration.</summary>
    /// <param name="readable">Whether reads are allowed.</param>
    /// <param name="seekable">Whether seeking is allowed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(true, false)]
    public async Task RejectsStreamCapabilities(bool readable, bool seekable)
    {
        await using var stream = new CapabilityStream(readable, seekable);
        await Assert.That(() => Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int>(), default)).Throws<ArgumentException>();
    }

    /// <summary>Caller mutations cannot change a previously requested projection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SnapshotsProjectionMap()
    {
        await using var stream = await NestedFile();
        var projection = new Dictionary<string, int> { ["original"] = ChildId };
        var query = Parquet.ReadByFieldIdAsync(stream, projection, default);
        projection.Clear();
        projection["mutated"] = UnknownId;
        var rows = await query.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0]["original"]).IsEqualTo(Payload);
    }

    /// <summary>Whole ordinary structs preserve their descendant values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectsWholeStruct()
    {
        await using var stream = await NestedFile();
        var rows = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["whole"] = 1 }, default).ToArrayAsync();
        var value = (IReadOnlyDictionary<string, object?>)rows[0]["whole"]!;
        await Assert.That(value["leaf"]).IsEqualTo(Payload);
    }

    /// <summary>An empty selection over a nested schema retains row count.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyNestedProjectionRetainsCardinality()
    {
        await using var stream = await NestedFile();
        var rows = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int>(), default).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(0);
    }

    /// <summary>A canceled request fails during enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HonorsCancellation()
    {
        await using var stream = await NestedFile();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var projection = new Dictionary<string, int> { ["v"] = ChildId };
        await Assert.That(async () => await Parquet.ReadByFieldIdAsync(stream, projection, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Duplicate schema identities cannot silently choose one field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsAmbiguousIdentifiers()
    {
        await using var stream = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["a"] = 1, ["b"] = Payload }];
        ParquetField[] fields = [ParquetField.Scalar("a", typeof(int)).WithFieldId(RequestedId), ParquetField.Scalar("b", typeof(int)).WithFieldId(RequestedId)];
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        await Assert.That(async () => await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["v"] = RequestedId }, default).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Collection descendants preserve values, empty collections and null collections.</summary>
    /// <param name="map">Whether to exercise a map instead of a list.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ProjectsCollectionDescendants(bool map)
    {
        await using var stream = new MemoryStream();
        var field = map
            ? ParquetField.Map(ItemsName, ParquetField.Scalar("key", typeof(string)), ParquetField.Scalar("value", typeof(int)).WithFieldId(RequestedId))
            : ParquetField.List(ItemsName, ParquetField.Scalar("element", typeof(int)).WithFieldId(RequestedId));
        object populated = map
            ? new Dictionary<string, object?> { ["first"] = Payload, ["second"] = null }
            : new object?[] { Payload, null };
        object empty = map ? new Dictionary<string, object?>() : Array.Empty<object?>();
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [ItemsName] = populated },
            new Dictionary<string, object?> { [ItemsName] = empty },
            new Dictionary<string, object?> { [ItemsName] = null },
        ];
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), [field], stream, default);
        var projected = await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["v"] = RequestedId }, default).ToArrayAsync();
        await Assert.That(projected.Length).IsEqualTo(rows.Length);
        await Assert.That(((System.Collections.Immutable.ImmutableArray<object?>)projected[0]["v"]!).SequenceEqual([Payload, null])).IsTrue();
        await Assert.That(((System.Collections.Immutable.ImmutableArray<object?>)projected[1]["v"]!).Length).IsEqualTo(0);
        await Assert.That(projected[ChildId]["v"]).IsNull();
    }

    /// <summary>Duplicate identities across list and map descendants remain ambiguous.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsAmbiguousCollectionDescendants()
    {
        await using var stream = new MemoryStream();
        ParquetField[] fields =
        [
            ParquetField.List("list", ParquetField.Scalar("element", typeof(int)).WithFieldId(RequestedId)),
            ParquetField.Map("map", ParquetField.Scalar("key", typeof(string)), ParquetField.Scalar("value", typeof(int)).WithFieldId(RequestedId)),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["list"] = new object?[] { Payload }, ["map"] = new Dictionary<string, object?> { ["key"] = Payload } },
        ];
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        await Assert.That(async () => await Parquet.ReadByFieldIdAsync(stream, new Dictionary<string, int> { ["v"] = RequestedId }, default).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates a one-row nested fixture with identities on group and leaf.</summary>
    /// <returns>The file in memory.</returns>
    private static async Task<MemoryStream> NestedFile()
    {
        var stream = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["root"] = new Dictionary<string, object?> { ["leaf"] = Payload } }];
        await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), [ParquetField.Struct("root", [ParquetField.Scalar("leaf", typeof(int)).WithFieldId(ChildId)]).WithFieldId(1)], stream, default);
        return stream;
    }

    /// <summary>Exposes independently controlled stream capability flags.</summary>
    /// <param name="readable">Whether reads are allowed.</param>
    /// <param name="seekable">Whether seeking is allowed.</param>
    private sealed class CapabilityStream(bool readable, bool seekable) : MemoryStream
    {
        /// <inheritdoc/>
        public override bool CanRead => readable;

        /// <inheritdoc/>
        public override bool CanSeek => seekable;
    }
}

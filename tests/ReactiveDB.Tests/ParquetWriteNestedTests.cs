// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Writes nested LIST, STRUCT and MAP groups and reads them back through the public reader.</summary>
public sealed class ParquetWriteNestedTests
{
    /// <summary>Second schema position or level.</summary>
    private const int Two = 2;

    /// <summary>Third schema position or level.</summary>
    private const int Three = 3;

    /// <summary>Fourth row identifier.</summary>
    private const int Four = 4;

    /// <summary>Converted LIST annotation.</summary>
    private const int ListAnnotation = 3;

    /// <summary>Sample coordinate.</summary>
    private const double Coordinate = 1.5;

    /// <summary>Sample nested number.</summary>
    private const long Depth = 7;

    /// <summary>Conventional LIST element name.</summary>
    private const string Element = "element";

    /// <summary>Conventional MAP value name.</summary>
    private const string Value = "value";

    /// <summary>Text where a list of integers is expected.</summary>
    private static readonly object?[] TextList = ["text"];

    /// <summary>Gets a schema with a nullable list, a two-level struct and a map of lists.</summary>
    private static ParquetField[] Schema =>
    [
        ParquetField.Scalar("id", typeof(int)).AsRequired(),
        ParquetField.List("tags", ParquetField.Scalar(Element, typeof(string))),
        ParquetField.Struct("point", [ParquetField.Scalar("x", typeof(double)), ParquetField.Struct("inner", [ParquetField.Scalar("z", typeof(long))])]),
        ParquetField.Map("attrs", ParquetField.Scalar("key", typeof(string)), ParquetField.List(Value, ParquetField.Scalar(Element, typeof(int)))),
        ParquetField.List("items", ParquetField.Struct(Element, [ParquetField.Scalar("a", typeof(int)), ParquetField.Scalar("b", typeof(string)).AsRequired()])),
    ];

    /// <summary>Distinguishes nulls at every nesting level after a write and reread, with each page option.</summary>
    /// <param name="compression">Page codec.</param>
    /// <param name="options">Whether to write checksums and dictionaries.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ParquetCompression.Uncompressed, false)]
    [Arguments(ParquetCompression.Snappy, true)]
    public async Task RoundTripsNullsAtEveryLevel(ParquetCompression compression, bool options)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>
        {
            Row(1, ["a", null, "a"], Point(Coordinate, Inner(Depth)), Attributes(), [Item(1, "x"), null, Item(null, "y")]),
            Row(Two, [], Point(null, null), new Dictionary<string, object?>(), []),
            Row(Three, null, Point(null, Inner(null)), null, null),
            new Dictionary<string, object?> { ["id"] = Four },
        };
        await using var output = new MemoryStream();
        var written = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), Schema, output, compression, options, options, CancellationToken.None);
        await Assert.That(written).IsEqualTo((long)rows.Count);
        await Assert.That(output.CanWrite).IsTrue();
        output.Position = 0;
        var actual = ParquetValueText.RenderAll(await Parquet.ReadAsync(output, CancellationToken.None).ToArrayAsync());
        await Assert.That(actual).IsEquivalentTo(
        [
            "{id:1,tags:[a,null,a],point:{x:1.5,inner:{z:7}},attrs:map[k:[1,null],n:null,e:[]],items:[{a:1,b:x},null,{a:null,b:y}]}",
            "{id:2,tags:[],point:{x:null,inner:null},attrs:map[],items:[]}",
            "{id:3,tags:null,point:{x:null,inner:{z:null}},attrs:null,items:null}",
            "{id:4,tags:null,point:null,attrs:null,items:null}",
        ]);
    }

    /// <summary>Publishes the declared groups, repetitions, annotations and level maxima.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesSchema()
    {
        await using var output = new MemoryStream();
        await Assert.That(await Parquet.WriteFieldsAsync(AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>(), Schema, output, CancellationToken.None)).IsEqualTo(0L);
        output.Position = 0;
        var schema = await Parquet.ReadSchemaAsync(output, CancellationToken.None);
        var text = new List<string>();
        foreach (var row in schema)
        {
            text.Add($"{string.Join('.', row.Path)}:{row.Repetition}:{row.ChildCount}:{row.ConvertedType}:{row.LogicalType}");
        }

        await Assert.That(text).IsEquivalentTo(
        [
            "::5::", "id:0:0::", "tags:1:1:3:3", "tags.list:2:1::", "tags.list.element:1:0:0:", "point:1:2::", "point.x:1:0::",
            "point.inner:1:1::", "point.inner.z:1:0::", "attrs:1:1:1:2", "attrs.key_value:2:2::", "attrs.key_value.key:0:0:0:",
            "attrs.key_value.value:1:1:3:3", "attrs.key_value.value.list:2:1::", "attrs.key_value.value.list.element:1:0::",
            "items:1:1:3:3", "items.list:2:1::", "items.list.element:1:2::", "items.list.element.a:1:0::", "items.list.element.b:0:0:0:",
        ]);
        var plan = ParquetNestedPlan.Create(schema, CancellationToken.None);
        await Assert.That(Levels(plan)).IsEquivalentTo(
        [
            "id=0/0/", "tags.list.element=3/1/2", "point.x=2/0/", "point.inner.z=3/0/", "attrs.key_value.key=2/1/2",
            "attrs.key_value.value.list.element=5/2/2,4", "items.list.element.a=4/1/2", "items.list.element.b=3/1/2",
        ]);
        output.Position = 0;
        await Assert.That(await Parquet.ReadAsync(output, CancellationToken.None).CountAsync()).IsEqualTo(0);
        await Assert.That(schema[Two].ConvertedType).IsEqualTo(ListAnnotation);
    }

    /// <summary>Rewrites an independent nested list file and reproduces its rows, paths and levels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RewritesReferenceLists()
    {
        var text = ParquetField.Scalar(Element, typeof(string));
        ParquetField[] fields = [ParquetField.List("a", ParquetField.List(Element, ParquetField.List(Element, text))), ParquetField.Scalar("b", typeof(int)).AsRequired()];
        await RewriteAsync(ParquetReferenceFixtures.NestedLists, fields);
    }

    /// <summary>Rewrites an independent nested map file and reproduces its rows, paths and levels.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RewritesReferenceMaps()
    {
        var inner = ParquetField.Map(Value, ParquetField.Scalar("key", typeof(int)), ParquetField.Scalar(Value, typeof(bool)).AsRequired());
        ParquetField[] fields =
        [
            ParquetField.Map("a", ParquetField.Scalar("key", typeof(string)), inner),
            ParquetField.Scalar("b", typeof(int)).AsRequired(),
            ParquetField.Scalar("c", typeof(double)).AsRequired(),
        ];
        await RewriteAsync(ParquetReferenceFixtures.NestedMaps, fields);
    }

    /// <summary>Rejects nulls in required fields and values of the wrong shape before the footer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidValues()
    {
        var list = ParquetField.List("v", ParquetField.Scalar(Element, typeof(int)));
        var map = ParquetField.Map("v", ParquetField.Scalar("key", typeof(string)), ParquetField.Scalar(Value, typeof(int)));
        var structure = ParquetField.Struct("v", [ParquetField.Scalar("x", typeof(int))]);
        await RejectAsync(ParquetField.Scalar("v", typeof(int)).AsRequired(), null);
        await RejectAsync(list, 1);
        await RejectAsync(list, TextList);
        await RejectAsync(map, 1);
        await RejectAsync(map, new Dictionary<object, object?> { [Guid.Empty] = 1 });
        await RejectAsync(map, new KeyValuePair<object, object?>[] { new(1, 1) });
        await RejectAsync(structure, 1);
        await RejectAsync(structure, new Dictionary<string, object?> { ["x"] = 1L });
    }

    /// <summary>Validates field declarations and schema lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidSchemas()
    {
        var scalar = ParquetField.Scalar("x", typeof(int));
        await Assert.That(static () => ParquetField.Scalar(string.Empty, typeof(int))).Throws<ArgumentException>();
        await Assert.That(static () => ParquetField.Scalar("x", typeof(decimal))).Throws<ArgumentException>();
        await Assert.That(static () => ParquetField.Scalar("x", null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetField.List("x", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => ParquetField.Map("x", null!, scalar)).Throws<ArgumentNullException>();
        await Assert.That(() => ParquetField.Map("x", scalar, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => ParquetField.Map("x", scalar, scalar)).Throws<ArgumentException>();
        await Assert.That(static () => ParquetField.Struct("x", null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetField.Struct("x", [])).Throws<ArgumentException>();
        await Assert.That(() => ParquetField.Struct("x", [scalar, null!])).Throws<ArgumentNullException>();
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>();
        await Assert.That(async () => await Parquet.WriteFieldsAsync(rows, [scalar, scalar], output, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await Parquet.WriteFieldsAsync(rows, (IReadOnlyList<ParquetField>)null!, output, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await Parquet.WriteFieldsAsync(null!, [scalar], output, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(output.Length).IsEqualTo(0L);
        await Assert.That(scalar.AsRequired().IsRequired).IsTrue();
        await Assert.That(scalar.IsRequired).IsFalse();
        await Assert.That(scalar.Name).IsEqualTo("x");
    }

    /// <summary>Observes cancellation before the first byte and leaves the caller stream open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ObservesCancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await using var output = new MemoryStream();
        var rows = new[] { new Dictionary<string, object?>() }.ToAsyncEnumerable();
        await Assert.That(async () => await Parquet.WriteFieldsAsync(rows, Schema, output, source.Token)).Throws<OperationCanceledException>();
        await Assert.That(output.CanWrite).IsTrue();
    }

    /// <summary>Reads a reference file, rewrites it with the declared fields and compares rows and leaf levels.</summary>
    /// <param name="reference">Independent Parquet bytes.</param>
    /// <param name="fields">Equivalent declared fields.</param>
    /// <returns>Test completion.</returns>
    private static async Task RewriteAsync(byte[] reference, ParquetField[] fields)
    {
        await using var source = new MemoryStream(reference);
        var rows = await Parquet.ReadAsync(source, CancellationToken.None).ToArrayAsync();
        source.Position = 0;
        var expected = ParquetNestedPlan.Create(await Parquet.ReadSchemaAsync(source, CancellationToken.None), CancellationToken.None);
        await using var output = new MemoryStream();
        await Assert.That(await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, output, CancellationToken.None)).IsEqualTo((long)rows.Length);
        output.Position = 0;
        var actual = ParquetValueText.RenderAll(await Parquet.ReadAsync(output, CancellationToken.None).ToArrayAsync());
        await Assert.That(actual).IsEquivalentTo(ParquetValueText.RenderAll(rows));
        output.Position = 0;
        var plan = ParquetNestedPlan.Create(await Parquet.ReadSchemaAsync(output, CancellationToken.None), CancellationToken.None);
        await Assert.That(Levels(plan)).IsEquivalentTo(Levels(expected));
    }

    /// <summary>Formats planned leaves.</summary>
    /// <param name="plan">Nested plan.</param>
    /// <returns>Path and levels for each leaf.</returns>
    private static List<string> Levels(ParquetNestedPlan plan)
    {
        var result = new List<string>();
        foreach (var leaf in plan.Leaves)
        {
            result.Add($"{string.Join('.', leaf.Path)}={leaf.MaxDefinitionLevel}/{leaf.MaxRepetitionLevel}/{string.Join(',', leaf.RepeatedAncestorDefinitionLevels)}");
        }

        return result;
    }

    /// <summary>Creates a map with a list, a null value and an empty list.</summary>
    /// <returns>The map.</returns>
    private static Dictionary<string, object?> Attributes() => new() { ["k"] = new object?[] { 1, null }, ["n"] = null, ["e"] = Array.Empty<object>() };

    /// <summary>Writes one value and expects an argument error.</summary>
    /// <param name="field">Field declaration.</param>
    /// <param name="value">Invalid value.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectAsync(ParquetField field, object? value)
    {
        await using var output = new MemoryStream();
        var rows = new[] { new Dictionary<string, object?> { ["v"] = value } }.ToAsyncEnumerable();
        await Assert.That(async () => await Parquet.WriteFieldsAsync(rows, [field], output, CancellationToken.None)).Throws<ArgumentException>();
    }

    /// <summary>Creates one row.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="tags">Tag list.</param>
    /// <param name="point">Point struct.</param>
    /// <param name="attrs">Attribute map.</param>
    /// <param name="items">Item list.</param>
    /// <returns>The row.</returns>
    private static Dictionary<string, object?> Row(int id, object?[]? tags, object? point, object? attrs, object?[]? items) =>
        new() { ["id"] = id, ["tags"] = tags, ["point"] = point, ["attrs"] = attrs, ["items"] = items };

    /// <summary>Creates a point struct.</summary>
    /// <param name="x">X coordinate.</param>
    /// <param name="inner">Inner struct.</param>
    /// <returns>The struct.</returns>
    private static Dictionary<string, object?> Point(double? x, object? inner) => new() { ["x"] = x, ["inner"] = inner };

    /// <summary>Creates an inner struct.</summary>
    /// <param name="z">Value.</param>
    /// <returns>The struct.</returns>
    private static Dictionary<string, object?> Inner(long? z) => new() { ["z"] = z };

    /// <summary>Creates an item struct.</summary>
    /// <param name="a">Optional number.</param>
    /// <param name="b">Required text.</param>
    /// <returns>The struct.</returns>
    private static Dictionary<string, object?> Item(int? a, string b) => new() { ["a"] = a, ["b"] = b };
}

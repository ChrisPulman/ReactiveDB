// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies physical sibling pruning and residual query behavior.</summary>
public sealed partial class ParquetNestedProjectionTests
{
    /// <summary>Nested struct field.</summary>
    private const string Inner = "inner";

    /// <summary>Unused sibling field.</summary>
    private const string Sibling = "sibling";

    /// <summary>Root integer field.</summary>
    private const string Outside = "outside";

    /// <summary>Flat dependency collection retains physical names without binding logical types.</summary>
    /// <param name="query">Bound SQL.</param>
    /// <param name="expected">Selected physical ordinals, or null for complete input.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT a + b AS result FROM input WHERE c > 1 ORDER BY a", "0,1,2")]
    [Arguments("SELECT input.b FROM input WHERE a > 1", "0,1")]
    [Arguments("SELECT 'a' AS label, b FROM input", "1")]
    [Arguments("SELECT p.a, b FROM input p", null)]
    [Arguments("SELECT * FROM input", null)]
    [Arguments("SELECT 1 FROM input", null)]
    [Arguments("SELECT \"a\" FROM input", null)]
    [Arguments("SELECT a, \u00E9 FROM input", null)]
    [Arguments("SELECT a FROM input JOIN input p ON a = p.b", null)]
    public async Task PlansFlatDependencies(string query, string? expected)
    {
        var selected = Parquet.PlanFlatProjection(["a", "b", "c", "unselected"], query);
        await Assert.That(selected is null ? null : string.Join(',', selected)).IsEqualTo(expected);
    }

    /// <summary>Physical names outside token syntax retain the binder's precedence rules.</summary>
    /// <param name="name">Unsupported physical name.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("input.a")]
    [Arguments("a$b")]
    [Arguments("\u00E9")]
    [Arguments("1a")]
    [Arguments("")]
    public async Task RetainsUnsupportedFlatNames(string name) =>
        await Assert.That(Parquet.PlanFlatProjection([name, "a"], "SELECT input.a FROM input")).IsNull();

    /// <summary>Evaluates a SQL expression on struct fields inside a repeated Parquet column.</summary>
    /// <param name="function">The stream SQL reader alias.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("read_parquet")]
    [Arguments("parquet_scan")]
    public async Task ProjectsFieldsThroughRepeatedElements(string function)
    {
        const string id = "id";
        const string items = "items";
        const string resultColumn = "projected";
        const int emptyListId = 2;
        const int nullListId = 3;
        const int expected = 7;
        const int populatedListLength = 2;
        ParquetField[] fields =
        [
            ParquetField.Scalar(id, typeof(int)),
            ParquetField.List(items, ParquetField.Struct("element", [ParquetField.Scalar("n", typeof(int)), ParquetField.Scalar(Sibling, typeof(string))])),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [id] = 1, [items] = new object?[] { null, new Dictionary<string, object?> { ["n"] = expected } } },
            new Dictionary<string, object?> { [id] = emptyListId, [items] = Array.Empty<object?>() },
            new Dictionary<string, object?> { [id] = nullListId, [items] = null },
        ];
        await using var stream = new TrackingStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        var metadata = await Parquet.ReadColumnMetadataAsync(stream, default);
        stream.Reads.Clear();
        var query = $"SELECT list_transform({items}, lambda item: struct_extract(item, 'n')) AS {resultColumn} FROM {function}('input') ORDER BY {id}";
        var projected = await Parquet.QueryParquetAsync(stream, query, default).ToListAsync();

        await Assert.That(projected.Count).IsEqualTo(rows.Length);
        var populated = (IReadOnlyList<object?>)projected[0][resultColumn]!;
        await Assert.That(populated.Count).IsEqualTo(populatedListLength);
        await Assert.That(populated[0]).IsNull();
        await Assert.That(populated[1]).IsEqualTo(expected);
        await Assert.That(((IReadOnlyList<object?>)projected[1][resultColumn]!).Count).IsEqualTo(0);
        await Assert.That(projected[2][resultColumn]).IsNull();
        foreach (var column in metadata)
        {
            var start = column.DictionaryPageOffset ?? column.DataPageOffset;
            var end = start + column.CompressedSize;
            await Assert.That(stream.Reads.Exists(read => read.Start < end && read.End > start))
                .IsEqualTo(column.Path[^1] != Sibling);
        }
    }

    /// <summary>Literal dotted root columns retain precedence over nested traversal.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PreservesLiteralDottedRootBinding()
    {
        const int rootValue = 2;
        ParquetField[] fields = [ParquetField.Struct("g", [ParquetField.Scalar("x", typeof(int))]), ParquetField.Scalar("g.x", typeof(int))];
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["g"] = new Dictionary<string, object?> { ["x"] = 1 }, ["g.x"] = rootValue }];
        await using var stream = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, default);
        var selected = await Parquet.QueryParquetAsync(stream, "SELECT g.x FROM read_parquet('input')", default).ToListAsync();
        await Assert.That(selected[0].Count).IsEqualTo(1);
        foreach (var value in selected[0].Values)
        {
            await Assert.That(value).IsEqualTo(rootValue);
        }
    }

    /// <summary>Dictionary and compressed chunks give the same results with and without projection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PreservesCompressedDictionaryValues()
    {
        await using var stream = await FixtureAsync(true);
        var projected = await Parquet.QueryParquetAsync(stream, "SELECT g.inner.x FROM parquet_scan('input')", default).ToListAsync();
        var complete = await Parquet.ReadAsync(stream, default).ToListAsync();
        for (var index = 0; index < projected.Count; index++)
        {
            var group = complete[index]["g"] as IReadOnlyDictionary<string, object?>;
            var inner = group?[Inner] as IReadOnlyDictionary<string, object?>;
            await Assert.That(projected[index]["g.inner.x"]).IsEqualTo(inner?["x"]);
        }

        await Assert.That(projected.Count).IsEqualTo(complete.Count);
    }

    /// <summary>Ambiguous names and semantic ancestors require the original physical reader.</summary>
    /// <param name="mode">Repeated, logical, converted or ambiguous guard.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task RetainsSemanticAncestors(int mode)
    {
        const int repeated = 2;
        const int ambiguous = 3;
        const int dotted = 4;
        var root = new ParquetSchemaRow("root", [], 0, null, null, null, 1, null, null, null, null, null);
        var group = new ParquetSchemaRow("g", ["g"], 1, null, null, mode == 0 ? repeated : 1, 1, null, null, mode == repeated ? 1 : null, mode == 1 ? 1 : null, null);
        var leaf = new ParquetSchemaRow("x", ["g", "x"], repeated, 1, null, 1, 0, null, null, null, null, null);
        List<ParquetSchemaRow> schema = [root, group, leaf];
        if (mode == ambiguous)
        {
            schema[0] = root with { ChildCount = repeated };
            schema.Add(group with { Name = "G", Path = ["G"] });
            schema.Add(leaf with { Path = ["G", "x"] });
        }
        else if (mode == dotted)
        {
            schema[0] = root with { ChildCount = repeated };
            schema.Add(leaf with { Name = "g.x", Path = ["g.x"], Depth = 1 });
        }

        var plan = ParquetNestedPlan.Create(schema, default);
        await Assert.That(Parquet.PlanNestedProjection(schema, plan, "SELECT g.x FROM input")).IsNull();
    }

    /// <summary>Direct selections preserve null ancestors and never read sibling chunks.</summary>
    /// <param name="selection">Selected path.</param>
    /// <param name="retained">Physical paths retained.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("g.inner.x", "g.inner.x")]
    [Arguments("g.inner", "g.inner.x,g.inner.y")]
    [Arguments("g", "g.inner.x,g.inner.y,g.sibling")]
    [Arguments(Outside, Outside)]
    [Arguments("tags", "tags.list.element")]
    public async Task ReadsOnlySelectedSubtree(string selection, string retained)
    {
        await using var stream = await FixtureAsync();
        var metadata = await Parquet.ReadColumnMetadataAsync(stream, default);
        stream.Reads.Clear();
        var rows = await Parquet.QueryParquetAsync(stream, $"SELECT {selection} FROM read_parquet('input')", default).ToListAsync();
        const int expectedRows = 3;
        await Assert.That(rows.Count).IsEqualTo(expectedRows);
        foreach (var column in metadata)
        {
            var start = column.DictionaryPageOffset ?? column.DataPageOffset;
            var end = start + column.CompressedSize;
            var touched = stream.Reads.Exists(read => read.Start < end && read.End > start);
            await Assert.That(touched).IsEqualTo(retained.Split(',').Contains(string.Join('.', column.Path), StringComparer.Ordinal));
        }

        if (selection == "g.inner.x")
        {
            await Assert.That(rows[0][selection]).IsEqualTo(1);
            await Assert.That(rows[1][selection]).IsNull();
            await Assert.That(rows[2][selection]).IsNull();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Predicates, expressions and multiple selections retain exactly their dependencies.</summary>
    /// <param name="query">SQL projection and predicate.</param>
    /// <param name="retained">Required physical leaf paths.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT g.inner.x FROM read_parquet('input') WHERE outside = 1", "g.inner.x,outside")]
    [Arguments("SELECT (g.inner.x) FROM read_parquet('input')", "g.inner.x")]
    [Arguments("SELECT g.inner.x, outside FROM read_parquet('input')", "g.inner.x,outside")]
    [Arguments("SELECT * FROM read_parquet('input')", "g.inner.x,g.inner.y,g.sibling,outside,tags.list.element")]
    [Arguments("SELECT input.outside FROM read_parquet('input')", "g.inner.x,g.inner.y,g.sibling,outside,tags.list.element")]
    [Arguments("SELECT g.inner.x + outside AS result FROM read_parquet('input') WHERE g.inner.y = 'payload' ORDER BY result", "g.inner.x,g.inner.y,outside")]
    public async Task ReadsExpressionDependencies(string query, string retained)
    {
        await using var stream = await FixtureAsync();
        var metadata = await Parquet.ReadColumnMetadataAsync(stream, default);
        stream.Reads.Clear();
        var rows = await Parquet.QueryParquetAsync(stream, query, default).ToListAsync();
        await Assert.That(rows.Count).IsGreaterThan(0);
        foreach (var column in metadata)
        {
            var start = column.DictionaryPageOffset ?? column.DataPageOffset;
            var end = start + column.CompressedSize;
            await Assert.That(stream.Reads.Exists(read => read.Start < end && read.End > start))
                .IsEqualTo(retained.Split(',').Contains(string.Join('.', column.Path), StringComparer.Ordinal));
        }
    }

    /// <summary>Unknown paths use normal binding errors instead of a fabricated projected schema.</summary>
    /// <param name="selection">Invalid path.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("missing")]
    [Arguments("g.inner.x.invalid")]
    [Arguments("tags.list.element")]
    public async Task RejectsUnknownPaths(string selection)
    {
        await using var stream = await FixtureAsync();
        await Assert.That(async () => await Parquet.QueryParquetAsync(stream, $"SELECT {selection} FROM read_parquet('input')", default).ToListAsync()).Throws<ArgumentException>();
    }

    /// <summary>Writes optional ancestors, multiple sibling chunks and a collection.</summary>
    /// <param name="dictionary">Whether to encode compressed dictionary pages.</param>
    /// <returns>An instrumented file.</returns>
    private static async Task<TrackingStream> FixtureAsync(bool dictionary = false)
    {
        ParquetField[] fields =
        [
            ParquetField.Struct("g", [ParquetField.Struct(Inner, [ParquetField.Scalar("x", typeof(int)), ParquetField.Scalar("y", typeof(string))]), ParquetField.Scalar(Sibling, typeof(string))]),
            ParquetField.Scalar(Outside, typeof(int)),
            ParquetField.List("tags", ParquetField.Scalar("element", typeof(int))),
        ];
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?>
            {
                ["g"] = new Dictionary<string, object?> { [Inner] = new Dictionary<string, object?> { ["x"] = 1, ["y"] = "payload" }, [Sibling] = "unused" },
                [Outside] = 1,
                ["tags"] = new object?[] { 1, null },
            },
            new Dictionary<string, object?> { ["g"] = new Dictionary<string, object?> { [Inner] = null, [Sibling] = "unused" }, [Outside] = 1, ["tags"] = Array.Empty<object?>() },
            new Dictionary<string, object?> { ["g"] = null, [Outside] = 1, ["tags"] = null },
        ];
        var stream = new TrackingStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, stream, dictionary ? ParquetCompression.Gzip : ParquetCompression.Uncompressed, false, dictionary, default);
        return stream;
    }

    /// <summary>Records physical ranges requested by the asynchronous reader.</summary>
    private sealed class TrackingStream : MemoryStream
    {
        /// <summary>Gets all completed reads.</summary>
        public List<(long Start, long End)> Reads { get; } = [];

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var start = Position;
            var count = await base.ReadAsync(buffer, cancellationToken);
            Reads.Add((start, start + count));
            return count;
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Recursive named schema round trips.</summary>
public sealed class AvroRecursiveTests
{
    /// <summary>Second node value.</summary>
    private const int SecondValue = 2;

    /// <summary>Value field name.</summary>
    private const string ValueField = "value";

    /// <summary>Label field name.</summary>
    private const string LabelField = "label";

    /// <summary>Children field name.</summary>
    private const string ChildrenField = "children";

    /// <summary>Lookup field name.</summary>
    private const string LookupField = "lookup";

    /// <summary>Inner field name.</summary>
    private const string InnerField = "inner";

    /// <summary>Parent field name.</summary>
    private const string ParentField = "parent";

    /// <summary>Round trips a nullable linked list in either union order.</summary>
    /// <param name="nullFirst">Whether null comes first in the union.</param>
    /// <param name="deflate">Whether to compress the container.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task RoundTripsLinkedList(bool nullFirst, bool deflate)
    {
        var union = nullFirst ? "[\"null\",\"Node\"]" : "[\"Node\",\"null\"]";
        var schema = $$$"""{"type":"record","name":"Node","fields":[{"name":"value","type":"int"},{"name":"next","type":{{{union}}}}]}""";
        var input = Node(1, Node(SecondValue, null));
        var row = await RoundTrip(schema, input, deflate);
        await Assert.That(row[ValueField]).IsEqualTo(1);
        var next = (IReadOnlyDictionary<string, object?>)row["next"]!;
        await Assert.That(next[ValueField]).IsEqualTo(SecondValue);
        await Assert.That(next["next"]).IsNull();
    }

    /// <summary>Round trips recursive records through arrays and maps.</summary>
    /// <param name="deflate">Whether to compress the container.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsRecursiveCollections(bool deflate)
    {
        const string schema = """
            {"type":"record","name":"Tree","namespace":"example","fields":[
              {"name":"label","type":"string"},
              {"name":"children","type":{"type":"array","items":"Tree"}},
              {"name":"lookup","type":{"type":"map","values":"example.Tree"}}]}
            """;
        var leaf = Tree("leaf", [], new());
        var input = Tree("root", [leaf], new() { ["key"] = leaf });
        var row = await RoundTrip(schema, input, deflate);
        await Assert.That(row[LabelField]).IsEqualTo("root");
        var children = (object?[])row[ChildrenField]!;
        await Assert.That(children.Length).IsEqualTo(1);
        var child = (IReadOnlyDictionary<string, object?>)children[0]!;
        await Assert.That(child[LabelField]).IsEqualTo("leaf");
        await Assert.That(((object?[])child[ChildrenField]!).Length).IsEqualTo(0);
        await Assert.That(((IReadOnlyDictionary<string, object?>)child[LookupField]!).Count).IsEqualTo(0);
        var lookup = (IReadOnlyDictionary<string, object?>)row[LookupField]!;
        await Assert.That(lookup.Count).IsEqualTo(1);
        var mapped = (IReadOnlyDictionary<string, object?>)lookup["key"]!;
        await Assert.That(mapped[LabelField]).IsEqualTo("leaf");
        await Assert.That(((object?[])mapped[ChildrenField]!).Length).IsEqualTo(0);
        await Assert.That(((IReadOnlyDictionary<string, object?>)mapped[LookupField]!).Count).IsEqualTo(0);
    }

    /// <summary>Round trips a nested record that references its enclosing record.</summary>
    /// <param name="nullFirst">Whether null comes first in the union.</param>
    /// <param name="deflate">Whether to compress the container.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task RoundTripsEnclosingReference(bool nullFirst, bool deflate)
    {
        var union = nullFirst ? "[\"null\",\"Outer\"]" : "[\"Outer\",\"null\"]";
        var schema = $$$"""
            {"type":"record","name":"Outer","namespace":"example","fields":[
              {"name":"name","type":"string"},
              {"name":"inner","type":{"type":"record","name":"Inner","fields":[{"name":"parent","type":{{{union}}}}]}}]}
            """;
        var terminal = new Dictionary<string, object?> { ["name"] = "end", [InnerField] = new Dictionary<string, object?> { [ParentField] = null } };
        var input = new Dictionary<string, object?> { ["name"] = "start", [InnerField] = new Dictionary<string, object?> { [ParentField] = terminal } };
        var row = await RoundTrip(schema, input, deflate);
        await Assert.That(row["name"]).IsEqualTo("start");
        var inner = (IReadOnlyDictionary<string, object?>)row[InnerField]!;
        var parent = (IReadOnlyDictionary<string, object?>)inner[ParentField]!;
        await Assert.That(parent["name"]).IsEqualTo("end");
        var terminalInner = (IReadOnlyDictionary<string, object?>)parent[InnerField]!;
        await Assert.That(terminalInner[ParentField]).IsNull();
    }

    /// <summary>Creates a linked-list node.</summary>
    /// <param name="value">Node value.</param>
    /// <param name="next">Next node or null.</param>
    /// <returns>The node record.</returns>
    private static Dictionary<string, object?> Node(int value, object? next) => new() { [ValueField] = value, ["next"] = next };

    /// <summary>Creates a tree record.</summary>
    /// <param name="label">Node label.</param>
    /// <param name="children">Array of child records.</param>
    /// <param name="lookup">Map of child records.</param>
    /// <returns>The tree record.</returns>
    private static Dictionary<string, object?> Tree(string label, object?[] children, Dictionary<string, object?> lookup) =>
        new() { [LabelField] = label, [ChildrenField] = children, [LookupField] = lookup };

    /// <summary>Writes and reads one record.</summary>
    /// <param name="schema">Avro record schema.</param>
    /// <param name="row">Record to round trip.</param>
    /// <param name="deflate">Whether to compress the container.</param>
    /// <returns>The decoded record.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>> RoundTrip(string schema, IReadOnlyDictionary<string, object?> row, bool deflate)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, Rows(row), deflate);
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        return rows[0];
    }

    /// <summary>Yields one record.</summary>
    /// <param name="row">The record to yield.</param>
    /// <returns>The record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(IReadOnlyDictionary<string, object?> row)
    {
        await Task.CompletedTask;
        yield return row;
    }
}

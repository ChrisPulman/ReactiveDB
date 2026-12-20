// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks conversion of nested tuple and tagged union values.</summary>
public sealed class SqlTaggedNestingTests
{
    /// <summary>Converts list elements and detaches tuple fields from mutable input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListOfTuples()
    {
        const int expected = 12;
        var column = new SqlColumn("v TUPLE(INTEGER, VARCHAR)[]", [], []);
        object?[] fields = ["12", null];
        object?[] input = [fields, null];
        var list = (IList)column.ConvertValue(input)!;
        var tuple = (SqlTuple)list[0]!;
        fields[0] = "99";
        input[0] = null;
        await Assert.That(tuple[0]).IsEqualTo(expected);
        await Assert.That(tuple[1]).IsNull();
        await Assert.That(list[1]).IsNull();
        await Assert.That(list[0]).IsSameReferenceAs(tuple);
    }

    /// <summary>Converts a union containing a tuple and preserves its declared tag.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnionOfTuple()
    {
        const int expected = 23;
        var column = new SqlColumn("v UNION(Pair TUPLE(INTEGER, VARCHAR), text VARCHAR)", [], []);
        object?[] fields = ["23", null];
        var source = new Dictionary<string, object?> { ["pair"] = fields };
        var union = (SqlUnion.Value)column.ConvertValue(source)!;
        var tuple = (SqlTuple)union.Member!;
        fields[0] = "99";
        source["pair"] = null;
        await Assert.That(union.Label).IsEqualTo("Pair");
        await Assert.That(tuple[0]).IsEqualTo(expected);
        await Assert.That(tuple[1]).IsNull();
        var activeNull = (SqlUnion.Value)column.ConvertValue(new Dictionary<string, object?> { ["PAIR"] = null })!;
        await Assert.That(activeNull.Label).IsEqualTo("Pair");
        await Assert.That(activeNull.Member).IsNull();
        await Assert.That(column.ConvertValue(null)).IsNull();
    }

    /// <summary>Converts union fields nested within tuples.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TupleOfUnion()
    {
        const int expected = 34;
        var column = new SqlColumn("v TUPLE(UNION(Number INTEGER, text VARCHAR), UNION(Number INTEGER, text VARCHAR))", [], []);
        var member = new Dictionary<string, object?> { ["number"] = "34" };
        var activeNull = new Dictionary<string, object?> { ["text"] = null };
        object?[] input = [member, activeNull];
        var tuple = (SqlTuple)column.ConvertValue(input)!;
        member["number"] = "99";
        var first = (SqlUnion.Value)tuple[0]!;
        var second = (SqlUnion.Value)tuple[1]!;
        await Assert.That(first.Label).IsEqualTo("Number");
        await Assert.That(first.Member).IsEqualTo(expected);
        await Assert.That(second.Label).IsEqualTo("text");
        await Assert.That(second.Member).IsNull();
    }

    /// <summary>Converts tuple and union children inside records and maps.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StructAndMap()
    {
        const int expected = 45;
        var column = new SqlColumn("v STRUCT(pair TUPLE(INTEGER, VARCHAR), choices MAP(INTEGER, UNION(Pair TUPLE(INTEGER, VARCHAR), text VARCHAR)))", [], []);
        object?[] fields = ["45", null];
        var member = new Dictionary<string, object?> { ["pair"] = fields };
        var entries = new object?[] { new object?[] { "1", member }, new object?[] { "2", null } };
        var source = new Dictionary<string, object?> { ["pair"] = new object?[] { null, "record" }, ["choices"] = new Dictionary<string, object?> { ["$map"] = entries } };
        var record = (IReadOnlyDictionary<string, object?>)column.ConvertValue(source)!;
        var pair = (SqlTuple)record["pair"]!;
        var map = (SqlMap)record["choices"]!;
        var union = (SqlUnion.Value)map[0].Value!;
        var nested = (SqlTuple)union.Member!;
        fields[0] = "99";
        await Assert.That(pair[0]).IsNull();
        await Assert.That(pair[1]).IsEqualTo("record");
        await Assert.That(union.Label).IsEqualTo("Pair");
        await Assert.That(nested[0]).IsEqualTo(expected);
        await Assert.That(nested[1]).IsNull();
        await Assert.That(map[1].Value).IsNull();
    }
}

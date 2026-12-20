// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises validation and recovery of typed tuple and union values.</summary>
public sealed class SqlTaggedValuesTests
{
    /// <summary>A value that cannot be converted to an integer.</summary>
    private const string InvalidInteger = "not-an-integer";

    /// <summary>Expected field count and extra tuple value.</summary>
    private const int PairLength = 2;

    /// <summary>Tuple with too few values.</summary>
    private static readonly object?[] ShortTuple = [1];

    /// <summary>Tuple with too many values.</summary>
    private static readonly object?[] LongTuple = [1, "a", PairLength];

    /// <summary>Tuple with an invalid integer.</summary>
    private static readonly object?[] InvalidTuple = [InvalidInteger, "a"];

    /// <summary>Tuple values read from storage.</summary>
    private static readonly object?[] StoredTuple = ["42", "a"];

    /// <summary>Rejects scalars, wrong arity, and invalid tuple members.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TupleRejectsMalformedValues()
    {
        var column = new SqlColumn("pair TUPLE(INTEGER, VARCHAR)", [], []);
        await Assert.That(() => column.ConvertValue(1)).Throws<FormatException>();
        await Assert.That(() => column.ConvertValue(ShortTuple)).Throws<FormatException>();
        await Assert.That(() => column.ConvertValue(LongTuple)).Throws<FormatException>();
        await Assert.That(() => column.ConvertValue(InvalidTuple)).Throws<FormatException>();
    }

    /// <summary>Recovers tuple fields from persisted arrays with child conversion.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TupleRecoversStoredValues()
    {
        const int expected = 42;
        var column = new SqlColumn("pair TUPLE(INTEGER, VARCHAR)", [], []);
        var tuple = await Assert.That(column.ConvertValue(StoredTuple)).IsTypeOf<SqlTuple>();
        await Assert.That(tuple!.Count).IsEqualTo(PairLength);
        await Assert.That(tuple[0]).IsEqualTo(expected);
        await Assert.That(tuple[1]).IsEqualTo("a");
    }

    /// <summary>Rejects scalars, malformed envelopes, unknown tags and invalid union members.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnionRejectsMalformedValues()
    {
        var column = new SqlColumn("choice UNION(i INTEGER, s VARCHAR)", [], []);
        await Assert.That(() => column.ConvertValue(1)).Throws<FormatException>();
        await Assert.That(() => column.ConvertValue(new Dictionary<string, object?>())).Throws<FormatException>();
        await Assert.That(() => column.ConvertValue(new Dictionary<string, object?> { ["i"] = 1, ["s"] = "a" })).Throws<FormatException>();
        await Assert.That(() => column.ConvertValue(new Dictionary<string, object?> { ["unknown"] = 1 })).Throws<FormatException>();
        await Assert.That(() => column.ConvertValue(new Dictionary<string, object?> { ["i"] = InvalidInteger })).Throws<FormatException>();
        var unknown = SqlUnion.Pack<object>(["unknown"], [static _ => 1])(new());
        var invalid = SqlUnion.Pack<object>(["i"], [static _ => InvalidInteger])(new());
        await Assert.That(() => column.ConvertValue(unknown)).Throws<FormatException>();
        await Assert.That(() => column.ConvertValue(invalid)).Throws<FormatException>();
    }

    /// <summary>Recovers a single union member, converts its value and preserves declared tag spelling.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnionRecoversStoredValue()
    {
        const int expected = 42;
        var column = new SqlColumn("choice UNION(Number INTEGER, text VARCHAR)", [], []);
        var recovered = column.ConvertValue(new Dictionary<string, object?> { ["number"] = "42" });
        var tag = SqlUnion.Bind<object>("UNION_TAG", [_ => recovered]);
        var member = SqlUnion.Bind<object>("UNION_EXTRACT", [_ => recovered, static _ => "NUMBER"]);
        await Assert.That(tag!(new())).IsEqualTo("Number");
        await Assert.That(member!(new())).IsEqualTo(expected);
    }
}

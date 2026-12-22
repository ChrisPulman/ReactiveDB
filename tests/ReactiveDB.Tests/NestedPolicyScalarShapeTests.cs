// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scalar inputs against nested cast shapes.</summary>
public sealed class NestedPolicyScalarShapeTests
{
    /// <summary>The target struct type.</summary>
    private const string StructType = "STRUCT(x INTEGER)";

    /// <summary>The target union type.</summary>
    private const string UnionType = "UNION(x INTEGER)";

    /// <summary>The target map type.</summary>
    private const string MapType = "MAP(INTEGER, INTEGER)";

    /// <summary>The target tuple type.</summary>
    private const string TupleType = "TUPLE(INTEGER, INTEGER)";

    /// <summary>Reports the root path and shape requirement for a scalar source.</summary>
    /// <param name="type">The target nested type.</param>
    /// <param name="reason">The expected shape diagnostic.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(StructType, "Expected a structure.")]
    [Arguments(UnionType, "Expected a union value.")]
    [Arguments(MapType, "Expected a map.")]
    [Arguments(TupleType, "Tuple value must be an ordered sequence.")]
    public async Task Cast_ScalarSource_ReportsShapeFailure(string type, string reason) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT CAST(42 AS {type}) AS value", CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage($"Cannot convert nested value at $. {reason}");

    /// <summary>Returns null when a scalar source does not match the target nested shape.</summary>
    /// <param name="type">The target nested type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(StructType)]
    [Arguments(UnionType)]
    [Arguments(MapType)]
    [Arguments(TupleType)]
    public async Task TryCast_ScalarSource_ReturnsNull(string type)
    {
        var row = await new Database().Current.QuerySql($"SELECT TRY_CAST(42 AS {type}) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsNull();
    }
}

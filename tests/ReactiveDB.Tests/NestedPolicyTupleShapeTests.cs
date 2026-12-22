// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested tuple conversion when a map has the wrong shape.</summary>
public sealed class NestedPolicyTupleShapeTests
{
    /// <summary>Tuple with a scalar in its second position.</summary>
    private const string TupleValue = "ROW(1, 42)";

    /// <summary>Tuple type requiring a map in its second position.</summary>
    private const string TupleType = "TUPLE(INTEGER, MAP(INTEGER, INTEGER))";

    /// <summary>Struct containing a tuple with a scalar in its second position.</summary>
    private const string StructValue = "STRUCT_PACK(Outer := ROW(1, 42))";

    /// <summary>Struct type requiring a map in the second tuple position.</summary>
    private const string StructType = "STRUCT(Outer TUPLE(INTEGER, MAP(INTEGER, INTEGER)))";

    /// <summary>Reports the target path and expected shape for a non-map tuple element.</summary>
    /// <param name="value">Source expression.</param>
    /// <param name="type">Target type.</param>
    /// <param name="message">Expected conversion error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TupleValue, TupleType, "Cannot convert nested value at $[2]. Expected a map.")]
    [Arguments(StructValue, StructType, "Cannot convert nested value at $.Outer[2]. Expected a map.")]
    public async Task Cast_WrongMapShape_ReportsTuplePath(string value, string type, string message)
    {
        var snapshot = new Database().Current;
        var error = await Assert.That(async () => await snapshot.QuerySql($"SELECT CAST({value} AS {type}) AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo(message);
    }

    /// <summary>Returns null when a tuple element cannot be converted to a map.</summary>
    /// <param name="value">Source expression.</param>
    /// <param name="type">Target type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TupleValue, TupleType)]
    [Arguments(StructValue, StructType)]
    public async Task TryCast_WrongMapShape_ReturnsNull(string value, string type)
    {
        var row = await new Database().Current.QuerySql($"SELECT TRY_CAST({value} AS {type}) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsNull();
    }
}

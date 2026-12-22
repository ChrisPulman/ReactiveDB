// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks strict and tolerant conversions of nested tuple values.</summary>
public sealed class NestedPolicyTuplesTests
{
    /// <summary>Reports the first missing or extra tuple position and the nested failing position.</summary>
    /// <param name="value">Source tuple expression.</param>
    /// <param name="type">Target tuple type.</param>
    /// <param name="path">Expected one-based failure path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ROW(1)", "TUPLE(INTEGER, INTEGER, INTEGER)", "$[2]")]
    [Arguments("ROW(1, 2, 3, 4)", "TUPLE(INTEGER, INTEGER)", "$[3]")]
    [Arguments("ROW(1, ROW('bad', 2))", "TUPLE(INTEGER, TUPLE(INTEGER, INTEGER))", "$[2][1]")]
    [Arguments("ROW(1, ROW(2))", "TUPLE(INTEGER, TUPLE(INTEGER, INTEGER))", "$[2][2]")]
    [Arguments("ROW(1, ROW(2, 3, 4))", "TUPLE(INTEGER, TUPLE(INTEGER, INTEGER))", "$[2][3]")]
    public async Task CastReportsFirstFailure(string value, string type, string path)
    {
        FormatException? failure = null;
        try
        {
            _ = await new Database().Current.QuerySql($"SELECT CAST({value} AS {type}) AS result", CancellationToken.None).SingleAsync();
        }
        catch (FormatException exception)
        {
            failure = exception;
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(failure!.Message).IsEqualTo($"Cannot convert nested value at {path}.");
    }

    /// <summary>Returns null for invalid tuple arity and nested leaf conversion.</summary>
    /// <param name="value">Source tuple expression.</param>
    /// <param name="type">Target tuple type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ROW(1)", "TUPLE(INTEGER, INTEGER, INTEGER)")]
    [Arguments("ROW(1, 2, 3, 4)", "TUPLE(INTEGER, INTEGER)")]
    [Arguments("ROW(1, ROW('bad', 2))", "TUPLE(INTEGER, TUPLE(INTEGER, INTEGER))")]
    [Arguments("ROW(1, ROW(2))", "TUPLE(INTEGER, TUPLE(INTEGER, INTEGER))")]
    [Arguments("ROW(1, ROW(2, 3, 4))", "TUPLE(INTEGER, TUPLE(INTEGER, INTEGER))")]
    public async Task TryCastReturnsNull(string value, string type)
    {
        var row = await new Database().Current.QuerySql($"SELECT TRY_CAST({value} AS {type}) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsNull();
    }
}

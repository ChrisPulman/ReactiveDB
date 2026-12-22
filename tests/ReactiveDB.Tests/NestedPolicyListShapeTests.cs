// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list shape failures inside struct casts.</summary>
public sealed class NestedPolicyListShapeTests
{
    /// <summary>The result column name.</summary>
    private const string Result = "value";

    /// <summary>Strict conversion reports a scalar in a list field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cast_ScalarInListField_ReportsFieldPath()
    {
        const string sql = "SELECT CAST(STRUCT_PACK(a := 42) AS STRUCT(A INTEGER[])) AS value";
        var error = await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $.A. Expected a list or array.");
    }

    /// <summary>Tolerant conversion nulls the whole struct for a scalar list field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TryCast_ScalarInListField_ReturnsNull()
    {
        const string sql = "SELECT TRY_CAST(STRUCT_PACK(a := 42) AS STRUCT(A INTEGER[])) AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsNull();
    }

    /// <summary>Binary data is not treated as a list of integer values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cast_BinaryInListField_ReportsFieldPath()
    {
        var template = SqlParameters.Prepare("SELECT CAST(STRUCT_PACK(a := FROM_HEX(?)) AS STRUCT(A INTEGER[])) AS value");
        var snapshot = new Database().Current;
        var error = await Assert.That(async () => await template.Bind("0102").Query(snapshot, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $.A. Expected a list or array.");
    }

    /// <summary>Tolerant conversion nulls the whole struct for a binary list field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TryCast_BinaryInListField_ReturnsNull()
    {
        var template = SqlParameters.Prepare("SELECT TRY_CAST(STRUCT_PACK(a := FROM_HEX(?)) AS STRUCT(A INTEGER[])) AS value");
        var row = await template.Bind("0102").Query(new Database().Current, CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsNull();
    }

    /// <summary>Strict conversion reports the one-based position of a bad nested list field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cast_ScalarInNestedListField_ReportsPosition()
    {
        const string sql = "SELECT CAST(STRUCT_PACK(a := [STRUCT_PACK(b := [1]), STRUCT_PACK(b := 42)]) AS STRUCT(A STRUCT(B INTEGER[])[])) AS value";
        var error = await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $.A[2].B. Expected a list or array.");
    }

    /// <summary>Tolerant conversion nulls the whole struct for a nested list shape failure.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TryCast_ScalarInNestedListField_ReturnsNull()
    {
        const string sql = "SELECT TRY_CAST(STRUCT_PACK(a := [STRUCT_PACK(b := [1]), STRUCT_PACK(b := 42)]) AS STRUCT(A STRUCT(B INTEGER[])[])) AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsNull();
    }
}

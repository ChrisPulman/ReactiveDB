// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested fixed-array conversion diagnostics and null handling.</summary>
public sealed class NestedPolicyArraysTests
{
    /// <summary>Expected converted value.</summary>
    private const int Four = 4;

    /// <summary>Reports the failing element or the array whose length is invalid.</summary>
    /// <param name="input">Source struct expression.</param>
    /// <param name="type">Target struct declaration.</param>
    /// <param name="path">Expected one-based failure path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("STRUCT_PACK(field := ['1'])", "STRUCT(field INTEGER[2])", "$.field")]
    [Arguments("STRUCT_PACK(field := ['1', '2', '3'])", "STRUCT(field INTEGER[2])", "$.field")]
    [Arguments("STRUCT_PACK(field := [['1', '2']])", "STRUCT(field INTEGER[2][2])", "$.field")]
    [Arguments("STRUCT_PACK(field := [['1', '2'], ['3']])", "STRUCT(field INTEGER[2][2])", "$.field[2]")]
    [Arguments("STRUCT_PACK(field := [['1', '2'], ['bad', '4']])", "STRUCT(field INTEGER[2][2])", "$.field[2][1]")]
    public async Task FailurePaths(string input, string type, string path)
    {
        var snapshot = new Database().Current;
        var token = CancellationToken.None;
        await Assert.That(async () => await snapshot.QuerySql($"SELECT CAST({input} AS {type}) AS value", token).SingleAsync(token))
            .Throws<FormatException>().WithMessage($"Cannot convert nested value at {path}.");
        var row = await snapshot.QuerySql($"SELECT TRY_CAST({input} AS {type}) AS value", token).SingleAsync(token);
        await Assert.That(row["value"]).IsNull();
    }

    /// <summary>Preserves null arrays and null elements without treating them as conversion failures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Nulls()
    {
        const string sql = "SELECT a.field AS missing_array, b.field[1][1] AS missing_element, b.field[2][2] AS value "
            + "FROM (SELECT CAST(STRUCT_PACK(field := NULL) AS STRUCT(field INTEGER[2])) AS a, "
            + "CAST(STRUCT_PACK(field := [[NULL, '2'], ['3', '4']]) AS STRUCT(field INTEGER[2][2])) AS b) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["missing_array"]).IsNull();
        await Assert.That(row["missing_element"]).IsNull();
        await Assert.That(row["value"]).IsEqualTo(Four);
    }
}

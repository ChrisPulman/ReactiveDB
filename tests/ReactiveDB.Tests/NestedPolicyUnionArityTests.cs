// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks union conversion when the source has an invalid number of members.</summary>
public sealed class NestedPolicyUnionArityTests
{
    /// <summary>Output column name.</summary>
    private const string Result = "result";

    /// <summary>Strict casts report the union location and member-count failure.</summary>
    /// <param name="input">Source SQL expression.</param>
    /// <param name="target">Target SQL type.</param>
    /// <param name="message">Expected diagnostic.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("STRUCT_PACK(x := 1, y := 2)", "UNION(x INTEGER, y INTEGER)", "Cannot convert nested value at $. Expected one union member.")]
    [Arguments("STRUCT_PACK(outer := STRUCT_PACK(x := 1, y := 2))", "STRUCT(Outer UNION(x INTEGER, y INTEGER))", "Cannot convert nested value at $.Outer. Expected one union member.")]
    public async Task Cast_MultipleUnionMembers_ReportsLocation(string input, string target, string message)
    {
        var error = await Assert.That(async () => await new Database().Current.QuerySql(
            $"SELECT CAST({input} AS {target}) AS result",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo(message);
    }

    /// <summary>Tolerant casts return null for the entire value when a union has multiple members.</summary>
    /// <param name="input">Source SQL expression.</param>
    /// <param name="target">Target SQL type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("STRUCT_PACK(x := 1, y := 2)", "UNION(x INTEGER, y INTEGER)")]
    [Arguments("STRUCT_PACK(outer := STRUCT_PACK(x := 1, y := 2))", "STRUCT(Outer UNION(x INTEGER, y INTEGER))")]
    public async Task TryCast_MultipleUnionMembers_ReturnsNull(string input, string target)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT TRY_CAST({input} AS {target}) AS result",
            CancellationToken.None).SingleAsync();
        await Assert.That(row[Result]).IsNull();
    }

    /// <summary>The bound union converter rejects an empty dictionary.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Convert_EmptyDictionary_RejectsMissingMember()
    {
        var column = new SqlColumn("value UNION(x INTEGER, y INTEGER)", [], []);
        var error = await Assert.That(() => column.ConvertValue(new Dictionary<string, object?>())).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $. Expected one union member.");
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks diagnostics for unknown union shapes in ordered map values.</summary>
public sealed class NestedPolicyMapShapeTests
{
    /// <summary>Source map with a private key, member and payload.</summary>
    private const string Source = "MAP(['private-key'], [UNION_VALUE(private_member := 'private-payload')])";

    /// <summary>Target map with a different union shape.</summary>
    private const string Target = "MAP(VARCHAR, UNION(Allowed INTEGER))";

    /// <summary>Checks that diagnostics expose only the structural location.</summary>
    /// <param name="input">Source expression.</param>
    /// <param name="target">Destination type.</param>
    /// <param name="message">Exact safe diagnostic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Source, Target, "Cannot convert nested value at $[1].value. Unknown union member.")]
    [Arguments($"STRUCT_PACK(field := {Source})", $"STRUCT(Field {Target})", "Cannot convert nested value at $.Field[1].value. Unknown union member.")]
    public async Task StrictCastReportsSafeShapePath(string input, string target, string message) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT CAST({input} AS {target}) AS result", CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage(message);

    /// <summary>Returns null for the complete value when a map union shape is unknown.</summary>
    /// <param name="input">Source expression.</param>
    /// <param name="target">Destination type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Source, Target)]
    [Arguments($"STRUCT_PACK(field := {Source})", $"STRUCT(Field {Target})")]
    public async Task TryCastNullsWholeValue(string input, string target)
    {
        var row = await new Database().Current.QuerySql($"SELECT TRY_CAST({input} AS {target}) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsNull();
    }
}

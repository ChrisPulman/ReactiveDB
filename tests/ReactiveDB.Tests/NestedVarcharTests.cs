// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks canonical nested SQL text across explicit and implicit text conversion.</summary>
public sealed class NestedVarcharTests
{
    /// <summary>Formats containers without exposing runtime type names.</summary>
    /// <param name="input">SQL value.</param>
    /// <param name="expected">Canonical text.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("[1, NULL, 2]", "[1, NULL, 2]")]
    [Arguments("['', 'a''b']", "['', 'a''b']")]
    [Arguments("[]", "[]")]
    [Arguments("[true, false]", "[true, false]")]
    [Arguments("CAST([1, 2] AS INTEGER[2])", "[1, 2]")]
    [Arguments("STRUCT_PACK(a := 1, b := NULL)", "{'a': 1, 'b': NULL}")]
    [Arguments("MAP(['x'], [['', NULL]])", "{'x': ['', NULL]}")]
    [Arguments("MAP([], [])", "{}")]
    [Arguments("[STRUCT_PACK(a := [1, NULL])]", "[{'a': [1, NULL]}]")]
    public async Task Conversions(string input, string expected)
    {
        var snapshot = new Database().Current;
        string[] expressions =
        [
            $"CAST({input} AS VARCHAR)",
            $"({input})::VARCHAR",
            $"TRY_CAST({input} AS VARCHAR)",
            $"CAST(concat({input}) AS VARCHAR)",
            $"string_agg({input}, ',')",
        ];
        foreach (var expression in expressions)
        {
            var row = await snapshot.QuerySql($"SELECT {expression} AS value", CancellationToken.None).SingleAsync();
            await Assert.That(row["value"]).IsEqualTo(expected);
        }
    }
}

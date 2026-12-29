// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the JSON extraction operators.</summary>
public sealed class JsonArrowTests
{
    /// <summary>Arrows chain from the left and accept names, positions, paths and lists of paths. An arrow binds weaker than arithmetic and concatenation and stronger than comparisons.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Result cells.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""'{"a":{"b":[1,"x"]}}'::JSON -> 'a' -> 'b' ->> 1""", "x")]
    [Arguments("""'{"a":"x"}' -> 'a' AS a, '{"a":"x"}' ->> 'a' AS b""", "\"x\",x")]
    [Arguments("""'{"a":[1,2]}' -> '$.a[1]' AS a, '{"a":[1,2]}' ->> '/a/0' AS b""", "2,1")]
    [Arguments("""'{"a":1,"b":2}' ->> ['a', 'b'] AS a, '{"a":1}' ->> 'b' AS b, '{"a":null}' ->> 'a' AS c, '{"a":null}' -> 'a' AS d""", "[1 2],NULL,NULL,null")]
    [Arguments("""'{"a":1}' -> NULL AS a, NULL ->> 'a' AS b""", "NULL,NULL")]
    [Arguments("""list_transform(['{"a":1}'], x -> x -> 'a') AS a, list_transform([1, 2], x -> x + 1) AS b""", "[1],[2 3]")]
    [Arguments("""'{"a":"x"}' ->> 'a' = 'x' AS a, 'x' = ('{"a":"x"}' ->> 'a') AS b""", "True,True")]
    [Arguments("""'{"ay":"x"}' ->> 'a' || 'y'""", "x")]
    [Arguments("'[5,6]' ->> 0 + 1", "6")]
    [Arguments("""('{"a":"x"}' ->> 'a') || 'y'""", "xy")]
    [Arguments("""('{"a":"x"}' ->> 'b') IS NULL AS a, '{"a":"x"}' ->> 'a' IN ('x', 'y') AS b, ('{"a":5}' ->> 'a')::INTEGER + 1 AS c""", "True,True,6")]
    [Arguments("""typeof('{"a":1}' -> 'a') AS a, typeof('{"a":1}' ->> 'a') AS b""", "JSON,VARCHAR")]
    public async Task ArrowsExtract(string expression, string expected) =>
        await Assert.That(await QueryAnswers.ReadAsync($"SELECT {expression}")).IsEqualTo(expected);

    /// <summary>Broken documents, paths and missing operands are errors.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Part of the error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'broken' -> 'a'", "Invalid JSON document.")]
    [Arguments("""'{"a":1}' -> '$['""", "Invalid JSON path.")]
    [Arguments("""'{"a":1}' ->""", "Expected a column or literal")]
    public async Task InvalidArrowsFail(string expression, string expected)
    {
        var error = await Assert.That(async () => await QueryAnswers.ReadAsync($"SELECT {expression}")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains(expected);
    }
}

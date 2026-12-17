// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Recursive JSON cleanup semantics.</summary>
public sealed class JsonCleanTests
{
    /// <summary>Checks sorting, duplicate stability, precision, and null removal.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("""json_normalize('{"z":[{"b":null,"a":1}],"a":3,"a":2}')""", """{"a":3,"a":2,"z":[{"a":1,"b":null}]}""")]
    [Arguments("""json_strip_nulls('{"z":null,"b":[null,{"n":null,"v":false},[]],"a":{},"z":1}')""", """{"b":[null,{"v":false},[]],"a":{},"z":1}""")]
    [Arguments("json_normalize('[18446744073709551616,1.2345678901234567890123456789,1e999]')", "[18446744073709551616,1.2345678901234567890123456789,1e999]")]
    [Arguments("json_strip_nulls('1.2345678901234567890123456789')", "1.2345678901234567890123456789")]
    [Arguments("json_normalize('null')", "null")]
    [Arguments("json_strip_nulls('null')", "null")]
    [Arguments("""json_normalize('{"😀":1,"":2,"a":3}')""", """{"a":3,"\uE000":2,"\uD83D\uDE00":1}""")]
    [Arguments("json_normalize(NULL)", null)]
    [Arguments("json_strip_nulls(NULL)", null)]
    [Arguments("""json_normalize('{"z":true,"a\"b":"line\ntext","a":[]}')""", """{"a":[],"a\"b":"line\ntext","z":true}""")]
    [Arguments("""json_strip_nulls('"hello"')""", "\"hello\"")]
    public async Task Values(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects extra parameters and malformed documents.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_normalize()")]
    [Arguments("json_normalize('{}',true)")]
    [Arguments("json_strip_nulls()")]
    [Arguments("json_strip_nulls('{}',true)")]
    [Arguments("json_normalize('bad')")]
    [Arguments("json_strip_nulls('[1,]')")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}

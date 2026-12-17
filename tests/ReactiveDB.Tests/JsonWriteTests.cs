// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>JSON constructor integration tests.</summary>
public sealed class JsonWriteTests
{
    /// <summary>Verifies JSON creation.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected JSON.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("to_json(NULL)", null)]
    [Arguments("to_json(42)", "42")]
    [Arguments("json_quote('hello')", "\"hello\"")]
    [Arguments("json_array()", "[]")]
    [Arguments("json_object()", "{}")]
    [Arguments("json_object(NULL, 1, 'a', NULL)", "{\"a\":null}")]
    [Arguments("json_array(true, NULL, 1.5)", "[true,null,1.5]")]
    [Arguments("array_to_json([1,2])", "[1,2]")]
    [Arguments("row_to_json(struct_pack(a := 1))", "{\"a\":1}")]
    public async Task Create(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid constructor arguments.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("to_json()")]
    [Arguments("json_object(1)")]
    [Arguments("row_to_json(1)")]
    [Arguments("array_to_json(1)")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Rejects unsupported CLR operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Unsupported()
    {
        var reader = SqlJsonWrite.Bind<int>("TO_JSON", [static _ => new object()])!;
        await Assert.That(() => reader(0)).Throws<FormatException>();
    }
}

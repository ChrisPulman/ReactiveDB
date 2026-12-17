// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>JSON extraction behavior.</summary>
public sealed class JsonReadTests
{
    /// <summary>Expected ordered values.</summary>
    private static readonly object?[] Expected = ["2", null, "1"];

    /// <summary>Reads selected values.</summary>
    /// <param name="expression">Expression.</param>
    /// <param name="expected">Result.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_extract('{\"a\":1}', '$.a')", "1")]
    [Arguments("json_extract_path('[null]', '/0')", "null")]
    [Arguments("json_extract_string('[\"hello\"]', '/0')", "hello")]
    [Arguments("json_extract_path_text('[2]', '/0')", "2")]
    [Arguments("json_extract_string('[null]', '/0')", null)]
    [Arguments("json_value('[{}]', '/0')", null)]
    [Arguments("json_value('[[]]', '/0')", null)]
    [Arguments("json_value('[null]', '/0')", null)]
    [Arguments("json_value('[1]', '/0')", "1")]
    [Arguments("json_extract_string('[{}]', '/0')", "{}")]
    [Arguments("json_extract('[]', '/0')", null)]
    [Arguments("json_extract(NULL, '$')", null)]
    [Arguments("json_extract('{}', NULL)", null)]
    public async Task Read(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Checks existence, ordered paths and validation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Paths()
    {
        var row = await new Database().Current.QuerySql(
            "SELECT json_exists('[null]', '/0') AS present, json_exists('[]', '/0') AS absent, json_extract('[1,2]', ['/1', NULL, '/0']) AS items",
            CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["present"]!).IsTrue();
        await Assert.That((bool)row["absent"]!).IsFalse();
        await Assert.That((object?[])row["items"]!).IsEquivalentTo(Expected);
        await Assert.That(static () => new Database().Current.QuerySql("SELECT json_extract('[]')", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT json_extract('invalid', '$')", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}

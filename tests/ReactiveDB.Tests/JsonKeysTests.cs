// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks JSON object key enumeration.</summary>
public sealed class JsonKeysTests
{
    /// <summary>Checks object order, nested paths and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EnumeratesKeys()
    {
        await CheckAsync(
            """SELECT json_keys('{"z":1,"a":{"b":2}}'), json_keys('{"a":[{"x":1}]}','$.a[0]'), json_keys('{"a":{"b":1}}','/a'),"""
            + " json_keys('[]'), json_keys('1'), json_keys('null'), json_keys('{}'), json_keys('{}','$.missing'), json_keys(NULL), json_keys('{}',NULL)",
            [[new object?[] { "z", "a" }, new object?[] { "x" }, new object?[] { "b" }, Array.Empty<object?>(), Array.Empty<object?>(), Array.Empty<object?>(), Array.Empty<object?>(),
                null, null, null]]);
        await CheckAsync(
            """SELECT json_keys('{"a":{"x":1}}',['/a','/missing',NULL]), json_keys('{}',[])""",
            [[new object?[] { new object?[] { "x" }, null, null }, Array.Empty<object?>()]]);
    }

    /// <summary>Rejects malformed documents and arguments.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsInvalid()
    {
        foreach (var sql in new[]
        {
            "SELECT json_keys()", "SELECT json_keys('{}', '$', '$')", "SELECT json_keys(1)",
             "SELECT json_keys('{')", "SELECT json_keys('{}',1)", "SELECT json_keys('{}',[1])",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Checks nested list contents using SQL equality.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckAsync(string sql, object?[][] expected)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var column = 0;
            foreach (var value in rows[i].Values)
            {
                await Assert.That(SqlJoinKeys.Equal(value, expected[i][column])).IsTrue();
                column++;
            }
        }
    }
}

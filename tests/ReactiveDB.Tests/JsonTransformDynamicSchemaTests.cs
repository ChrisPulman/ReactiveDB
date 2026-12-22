// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests row-dependent JSON transformation structures.</summary>
public sealed class JsonTransformDynamicSchemaTests
{
    /// <summary>Uses each row's structure and propagates null inputs and structures.</summary>
    /// <param name="function">Transformation function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json_transform")]
    [Arguments("from_json")]
    [Arguments("json_transform_strict")]
    [Arguments("from_json_strict")]
    public async Task Transform_ChangingStructure_UsesEachRow(string function)
    {
        const int second = 2;
        const int third = 3;
        const int fourth = 4;
        const int fifth = 5;
        var sql = $"SELECT id, to_json({function}(input, structure)) AS result "
            + "FROM (VALUES (1, '{\"a\":\"2\",\"b\":\"three\"}', '{\"a\":\"INTEGER\"}'), "
            + "(2, '{\"a\":\"2\",\"b\":\"three\"}', '{\"b\":\"VARCHAR\"}'), "
            + "(3, '{\"a\":\"2\"}', NULL), (4, NULL, '{\"a\":\"INTEGER\"}'), "
            + "(5, '{\"a\":\"4\"}', '{\"a\":\"INTEGER\"}')) t(id,input,structure) ORDER BY id";

        await GroupingAssertions.CheckAsync(sql, [[1, "{\"a\":2}"], [second, "{\"b\":\"three\"}"], [third, null], [fourth, null], [fifth, "{\"a\":4}"]]);
    }

    /// <summary>Rejects invalid structures and non-text arguments read from row columns.</summary>
    /// <param name="values">Rows supplied to the query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("('1', '\"INTEGER\"'), ('1', '[]')")]
    [Arguments("('1', '\"INTEGER\"'), ('1', '\"UNKNOWN\"')")]
    [Arguments("('1', '\"INTEGER\"'), ('1', '{')")]
    [Arguments("('1', '\"INTEGER\"'), (2, '\"INTEGER\"')")]
    [Arguments("('1', '\"INTEGER\"'), ('1', 2)")]
    public async Task Transform_InvalidRow_Throws(string values)
    {
        var sql = $"SELECT json_transform(input, structure) AS result FROM (VALUES {values}) t(input,structure)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}

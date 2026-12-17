// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>JSON transformation coverage.</summary>
public sealed class JsonTransformTests
{
    /// <summary>Converts recursive values.</summary>
    /// <param name="expression">Expression.</param>
    /// <param name="expected">Serialized result.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_transform('{\"a\":[1,\"2\",null]}', '{\"a\":[\"INTEGER\"],\"c\":\"VARCHAR\"}')", "{\"a\":[1,2,null],\"c\":null}")]
    [Arguments("from_json('[{\"v\":1},null]', '[{\"v\":\"INTEGER\"}]')", "[{\"v\":1},null]")]
    [Arguments("from_json_strict('\"abc\"', '\"VARCHAR\"')", "\"abc\"")]
    [Arguments("json_transform_strict('1', '\"INTEGER\"')", "1")]
    [Arguments("json_transform('\"bad\"', '\"INTEGER\"')", null)]
    [Arguments("json_transform('null', '\"INTEGER\"')", null)]
    [Arguments("json_transform('null', '{}')", null)]
    [Arguments("json_transform('null', '[\"INTEGER\"]')", null)]
    [Arguments("json_transform('1', '{}')", null)]
    [Arguments("json_transform('1', '[\"INTEGER\"]')", null)]
    [Arguments("json_transform(NULL, '{}')", null)]
    [Arguments("json_transform('1', NULL)", null)]
    [Arguments("json_transform('1.25', '\"DECIMAL(4,2)\"')", "1.25")]
    [Arguments("json_transform('1', '\"UUID\"')", null)]
    public async Task Convert(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT to_json({expression}) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid transformations.</summary>
    /// <param name="expression">Expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_transform('1')")]
    [Arguments("json_transform(1, '{}')")]
    [Arguments("json_transform('1', 1)")]
    [Arguments("json_transform('1', '[]')")]
    [Arguments("json_transform('1', 'null')")]
    [Arguments("json_transform('1', '\"unknown\"')")]
    [Arguments("json_transform_strict('1', '{}')")]
    [Arguments("json_transform_strict('1', '[\"INTEGER\"]')")]
    [Arguments("json_transform_strict('\"bad\"', '\"INTEGER\"')")]
    [Arguments("json_transform_strict('\"bad\"', '\"DECIMAL(4,2)\"')")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}

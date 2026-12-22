// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks JSON transformation aliases and their declared result types.</summary>
public sealed class JsonTransformAliasTests
{
    /// <summary>Infers the literal target schema even when the input is null.</summary>
    /// <param name="alias">Transformation function.</param>
    /// <param name="schema">JSON target schema.</param>
    /// <param name="expected">Expected SQL type.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_transform", "\"BIGINT\"", "BIGINT")]
    [Arguments("from_json", "\"BIGINT\"", "BIGINT")]
    [Arguments("json_transform_strict", "\"BIGINT\"", "BIGINT")]
    [Arguments("from_json_strict", "\"BIGINT\"", "BIGINT")]
    [Arguments("from_json", "\"VARCHAR\"", "VARCHAR")]
    [Arguments("from_json", "\"DECIMAL(8,2)\"", "DECIMAL(8,2)")]
    public async Task LiteralSchemaDeterminesType(string alias, string schema, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT typeof({alias}(NULL, '{schema}')) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Lenient aliases retain valid values and replace failed conversions with null.</summary>
    /// <param name="alias">Transformation function.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_transform")]
    [Arguments("from_json")]
    public async Task LenientConversionFailuresBecomeNull(string alias)
    {
        var sql = $"SELECT to_json({alias}('[1,\"bad\",\"2\"]', '[\"BIGINT\"]')) AS result";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo("[1,null,2]");
    }

    /// <summary>Strict aliases reject failed conversions within nested values.</summary>
    /// <param name="alias">Transformation function.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_transform_strict")]
    [Arguments("from_json_strict")]
    public async Task StrictConversionFailuresThrow(string alias)
    {
        var sql = $"SELECT {alias}('[1,\"bad\",\"2\"]', '[\"BIGINT\"]') AS result";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks directional implicit map conversion for both recursive children.</summary>
public sealed class StructuralImplicitMapTests
{
    /// <summary>Checks typed null map operands without requiring runtime values.</summary>
    /// <param name="source">Source SQL type.</param>
    /// <param name="target">Target SQL type.</param>
    /// <param name="expected">Whether conversion is implicit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MAP(INTEGER, INTEGER)", "MAP(BIGINT, DOUBLE)", true)]
    [Arguments("MAP(BIGINT, INTEGER)", "MAP(INTEGER, DOUBLE)", false)]
    [Arguments("MAP(INTEGER, DOUBLE)", "MAP(BIGINT, INTEGER)", false)]
    [Arguments("MAP(INTEGER, INTEGER)", "MAP(INTEGER, INTEGER)", true)]
    [Arguments("MAP(INTEGER, INTEGER)", "INTEGER", false)]
    [Arguments("INTEGER", "MAP(INTEGER, INTEGER)", false)]
    [Arguments("MAP(INTEGER, INTEGER)", "STRUCT(k INTEGER)", false)]
    [Arguments("STRUCT(k INTEGER)", "MAP(INTEGER, INTEGER)", false)]
    [Arguments("MAP(INTEGER, MAP(INTEGER, INTEGER))", "MAP(BIGINT, MAP(BIGINT, DOUBLE))", true)]
    [Arguments("MAP(INTEGER, INTEGER)[]", "MAP(BIGINT, DOUBLE)[]", true)]
    [Arguments("MAP(INTEGER, STRUCT(x INTEGER))", "MAP(BIGINT, STRUCT(x BIGINT))", true)]
    public async Task DirectionalCompatibility(string source, string target, bool expected)
    {
        var sql = $"SELECT can_cast_implicitly(CAST(NULL AS {source}), CAST(NULL AS {target})) AS allowed";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["allowed"]).IsEqualTo(expected);
    }
}

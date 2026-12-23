// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks implicit conversion of tagged union and tuple declarations.</summary>
public sealed class TaggedImplicitTests
{
    /// <summary>Compares source and target types without evaluating typed null operands.</summary>
    /// <param name="source">Source SQL type.</param>
    /// <param name="target">Target SQL type.</param>
    /// <param name="expected">Expected implicit compatibility.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("UNION(a INTEGER)", "UNION(A BIGINT, text VARCHAR)", true)]
    [Arguments("UNION(a BIGINT, text VARCHAR)", "UNION(a INTEGER)", false)]
    [Arguments("UNION(a INTEGER)", "UNION(b BIGINT)", false)]
    [Arguments("UNION(a BIGINT)", "UNION(a INTEGER)", false)]
    [Arguments("UNION(a INTEGER, b VARCHAR)", "UNION(B VARCHAR, A BIGINT)", true)]
    [Arguments("UNION(a INTEGER)", "STRUCT(a INTEGER)", false)]
    [Arguments("STRUCT(a INTEGER)", "UNION(a INTEGER)", false)]
    [Arguments("UNION(a INTEGER)[]", "UNION(a BIGINT, b VARCHAR)[]", true)]
    [Arguments("UNION(a MAP(INTEGER, SMALLINT))", "UNION(A MAP(BIGINT, INTEGER))", true)]
    [Arguments("UNION(a UNION(x INTEGER))", "UNION(A UNION(X BIGINT, y VARCHAR))", true)]
    [Arguments("UNION(a UNION(x BIGINT))", "UNION(a UNION(x INTEGER))", false)]
    [Arguments("UNION(a TUPLE(INTEGER, VARCHAR))", "UNION(A TUPLE(BIGINT, VARCHAR))", true)]
    [Arguments("UNION(a TUPLE(INTEGER))", "UNION(a TUPLE(BIGINT, VARCHAR))", false)]
    [Arguments("UNION(a TUPLE(BIGINT))", "UNION(a TUPLE(INTEGER))", false)]
    [Arguments("TUPLE(INTEGER, UNION(x INTEGER))", "TUPLE(BIGINT, UNION(x BIGINT, y VARCHAR))", true)]
    [Arguments("TUPLE(INTEGER)", "STRUCT(a INTEGER)", false)]
    [Arguments("TUPLE(INTEGER)", "INTEGER", false)]
    [Arguments("INTEGER", "TUPLE(INTEGER)", false)]
    [Arguments("UNION(a TUPLE(INTEGER))", "UNION(a INTEGER)", false)]
    public async Task UnionAndTupleCompatibility(string source, string target, bool expected)
    {
        var sql = $"SELECT can_cast_implicitly(CAST(NULL AS {source}), CAST(NULL AS {target})) AS allowed";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["allowed"]).IsEqualTo(expected);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conversion policy for unknown union members.</summary>
public sealed class NestedPolicyUnknownTagTests
{
    /// <summary>Reports only the root path and generic reason for an unknown union member.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cast_UnknownUnionMember_ReportsRootPath()
    {
        const string sql = "SELECT CAST(UNION_VALUE(secret := 9) AS UNION(x INTEGER)) AS value";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage("Cannot convert nested value at $. Unknown union member.");
    }

    /// <summary>Reports the canonical target field path for an unknown nested union member.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cast_UnknownNestedUnionMember_ReportsCanonicalFieldPath()
    {
        const string sql = "SELECT CAST(STRUCT_PACK(outer := UNION_VALUE(secret := 9)) AS STRUCT(Outer UNION(x INTEGER))) AS value";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage("Cannot convert nested value at $.Outer. Unknown union member.");
    }

    /// <summary>Returns null for the entire union when its member is unknown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TryCast_UnknownUnionMember_ReturnsNull()
    {
        const string sql = "SELECT TRY_CAST(UNION_VALUE(secret := 9) AS UNION(x INTEGER)) AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsNull();
    }

    /// <summary>Returns null for the entire struct when its union member is unknown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TryCast_UnknownNestedUnionMember_ReturnsNull()
    {
        const string sql = "SELECT TRY_CAST(STRUCT_PACK(outer := UNION_VALUE(secret := 9)) AS STRUCT(Outer UNION(x INTEGER))) AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsNull();
    }
}

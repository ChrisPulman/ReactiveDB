// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conversion policy for nested struct fields.</summary>
public sealed class NestedPolicyStructTests
{
    /// <summary>Expected converted value.</summary>
    private const int Two = 2;

    /// <summary>Reports the target field path when a nested scalar cannot be converted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cast_NestedScalarFailure_ReportsTargetFieldPath()
    {
        const string sql = "SELECT CAST(STRUCT_PACK(OUTER := STRUCT_PACK(FIELD := 'bad')) AS STRUCT(outer STRUCT(field INTEGER))) AS value";
        var error = await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Cannot convert nested value at $.outer.field.");
    }

    /// <summary>Returns null for the entire struct when a nested scalar conversion fails.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TryCast_NestedScalarFailure_ReturnsNull()
    {
        const string sql = "SELECT TRY_CAST(STRUCT_PACK(OUTER := STRUCT_PACK(FIELD := 'bad')) AS STRUCT(outer STRUCT(field INTEGER))) AS value";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsNull();
    }

    /// <summary>Matches source fields case insensitively when conversion succeeds.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cast_NestedFieldNamesDifferInCase_ConvertsValue()
    {
        const string sql = "SELECT item.outer.field AS value FROM (SELECT CAST(STRUCT_PACK(OUTER := STRUCT_PACK(FIELD := '2')) AS STRUCT(outer STRUCT(field INTEGER))) AS item) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(Two);
    }
}

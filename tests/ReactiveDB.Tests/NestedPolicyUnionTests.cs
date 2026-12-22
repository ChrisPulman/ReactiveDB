// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested cast policy for active union members.</summary>
public sealed class NestedPolicyUnionTests
{
    /// <summary>Expected converted value.</summary>
    private const int FirstReading = 42;

    /// <summary>Reports the declared member and field names for a nested conversion failure.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StrictCastReportsCanonicalMemberAndField()
    {
        const string sql = "SELECT CAST(UNION_VALUE(member := STRUCT_PACK(field := 'bad')) AS UNION(Member STRUCT(Field INTEGER), Other VARCHAR)) AS result";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage("Cannot convert nested value at $.Member.Field.");
    }

    /// <summary>Returns null for the entire union when its active nested field fails conversion.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TryCastNullsUnionOnNestedFailure()
    {
        const string sql = "SELECT TRY_CAST(UNION_VALUE(member := STRUCT_PACK(field := 'bad')) AS UNION(Member STRUCT(Field INTEGER), Other VARCHAR)) AS result";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsNull();
    }

    /// <summary>Converts a valid active nested member with both cast policies.</summary>
    /// <param name="cast">Cast function.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CAST")]
    [Arguments("TRY_CAST")]
    public async Task ValidActiveMemberIsConverted(string cast)
    {
        var sql = "SELECT UNION_TAG(item) AS tag, UNION_EXTRACT(item, 'member')['Field'] AS value "
            + $"FROM (SELECT {cast}(UNION_VALUE(member := STRUCT_PACK(field := '42')) AS UNION(Member STRUCT(Field INTEGER), Other INTEGER)) AS item) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["tag"]).IsEqualTo("Member");
        await Assert.That(row["value"]).IsEqualTo(FirstReading);
    }
}

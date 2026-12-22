// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conversion policy through outer lists of structs.</summary>
public sealed class NestedPolicyListsTests
{
    /// <summary>Strict conversion reports both list indexes and the failing field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StrictCastReportsFieldInsideNestedLists()
    {
        const string sql = "SELECT CAST([[STRUCT_PACK(field := '1'), STRUCT_PACK(field := 'bad')]] AS STRUCT(field INTEGER)[][])";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage("Cannot convert nested value at $[1][2].field.");
    }

    /// <summary>Strict conversion reports the index of an item with the wrong list shape.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StrictCastReportsWrongListShape()
    {
        const string sql = "SELECT CAST([[STRUCT_PACK(field := '1')], 42] AS STRUCT(field INTEGER)[][])";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync())
            .Throws<FormatException>().WithMessage("Cannot convert nested value at $[2]. Expected a list or array.");
    }

    /// <summary>Tolerant conversion returns null for a failed field or list shape.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TryCastReturnsNullForNestedFailures()
    {
        const int expected = 2;
        const string sql = "SELECT TRY_CAST([[STRUCT_PACK(field := '1'), STRUCT_PACK(field := 'bad')]] AS STRUCT(field INTEGER)[][]) AS invalid_field, "
            + "TRY_CAST([[STRUCT_PACK(field := '1')], 42] AS STRUCT(field INTEGER)[][]) AS invalid_shape, "
            + "STRUCT_EXTRACT((TRY_CAST([[STRUCT_PACK(field := '2')]] AS STRUCT(field INTEGER)[][]))[1][1], 'field') AS valid";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["invalid_field"]).IsNull();
        await Assert.That(row["invalid_shape"]).IsNull();
        await Assert.That(row["valid"]).IsEqualTo(expected);
    }
}

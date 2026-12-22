// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that set alignment preserves strict explicit structure conversion.</summary>
public sealed class NestedPolicyShapeSetTests
{
    /// <summary>The error for extra explicit structure fields.</summary>
    private const string UnexpectedFields = "Cannot convert nested value at $. Unexpected structure fields.";

    /// <summary>Aligns disjoint fields and supplies nulls in both operand orders.</summary>
    /// <param name="reverse">Whether to reverse the set operands.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UnionAll_AlignsDisjointStructureFields(bool reverse)
    {
        const int rightValue = 2;
        const string left = "SELECT STRUCT_PACK(a := 1) AS value";
        const string right = "SELECT STRUCT_PACK(b := 2) AS value";
        var set = reverse ? $"{right} UNION ALL {left}" : $"{left} UNION ALL {right}";
        await GroupingAssertions.CheckAsync(
            $"SELECT value.a, value.b FROM ({set}) t",
            reverse ? [[null, rightValue], [1, null]] : [[1, null], [null, rightValue]]);
    }

    /// <summary>Widens common fields while retaining fields missing from one operand.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UnionAll_AlignsFieldsAfterStrictCasts()
    {
        const long widened = 2L;
        const int extra = 3;
        const string sql = "SELECT value.a, value.b FROM ("
            + "SELECT CAST(STRUCT_PACK(a := '1') AS STRUCT(a INTEGER)) AS value UNION ALL "
            + "SELECT CAST(STRUCT_PACK(a := '2', b := '3') AS STRUCT(a BIGINT, b INTEGER)) AS value) t";
        await GroupingAssertions.CheckAsync(sql, [[1L, null], [widened, extra]]);
    }

    /// <summary>Rejects extra fields inside explicit casts before set promotion.</summary>
    /// <param name="reverse">Whether the invalid cast is the right operand.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task UnionAll_DoesNotRelaxStrictCast(bool reverse)
    {
        const string invalid = "SELECT CAST(STRUCT_PACK(a := '1', b := '2') AS STRUCT(a INTEGER)) AS value";
        const string valid = "SELECT STRUCT_PACK(a := 3, b := 4) AS value";
        var sql = reverse ? $"{valid} UNION ALL {invalid}" : $"{invalid} UNION ALL {valid}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>().WithMessage(UnexpectedFields);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unsafe and incompatible recursive map promotions.</summary>
public sealed class StructuralMapCollisionTests
{
    /// <summary>Adjacent BIGINT keys that collapse to the same DOUBLE.</summary>
    private const string CollidingMap = "CAST(MAP([9007199254740992,9007199254740993], [1,2]) AS MAP(BIGINT, INTEGER))";

    /// <summary>Other operand forces floating-point key promotion.</summary>
    private const string DoubleMap = "CAST(MAP([1.0], [3]) AS MAP(DOUBLE, INTEGER))";

    /// <summary>Rejects collisions created while converting a set operand.</summary>
    /// <param name="operation">Set operation forcing a common key type.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("UNION ALL")]
    [Arguments("UNION")]
    [Arguments("INTERSECT")]
    [Arguments("EXCEPT")]
    public async Task LossyKeyPromotionCannotPublishDuplicateKeys(string operation)
    {
        var sql = $"SELECT {CollidingMap} AS v {operation} SELECT {DoubleMap} AS v";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Leaves incompatible map key and value declarations unresolved in either order.</summary>
    /// <param name="first">First map declaration.</param>
    /// <param name="second">Second map declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("MAP(BIT, INTEGER)", "MAP(INTEGER, INTEGER)")]
    [Arguments("MAP(INTEGER, BIT)", "MAP(INTEGER, INTEGER)")]
    [Arguments("MAP(INTEGER[], INTEGER)", "MAP(INTEGER, INTEGER)")]
    [Arguments("MAP(INTEGER, INTEGER[])", "MAP(INTEGER, INTEGER)")]
    public async Task IncompatibleChildrenHaveNoCommonDeclaration(string first, string second)
    {
        await Assert.That(SqlSetType.Common(first, second)).IsNull();
        await Assert.That(SqlSetType.Common(second, first)).IsNull();
    }

    /// <summary>Preserves unlike VALUES cells through dynamic fallback.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ValuesMapAndScalarRemainDistinct()
    {
        const int rowCount = 2;
        var rows = await new Database().Current.QuerySql("SELECT v FROM (VALUES (MAP([1],[2])), (7)) t(v)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0]["v"]).IsTypeOf<SqlMap>();
        const int scalar = 7;
        await Assert.That(rows[1]["v"]).IsEqualTo(scalar);
    }

    /// <summary>Does not coerce incompatible list and scalar map keys in VALUES.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ValuesIncompatibleMapKeysUseDynamicFallback()
    {
        const int rowCount = 2;
        const string sql = "SELECT v FROM (VALUES (CAST(MAP([[1]],[2]) AS MAP(INTEGER[], INTEGER))), "
            + "(CAST(MAP([1],[2]) AS MAP(INTEGER, INTEGER)))) t(v)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        var first = (SqlMap)rows[0]["v"]!;
        var second = (SqlMap)rows[1]["v"]!;
        await Assert.That(first[0].Key is System.Collections.IList).IsTrue();
        await Assert.That(second[0].Key).IsEqualTo(1);
    }
}

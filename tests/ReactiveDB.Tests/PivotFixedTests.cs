// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises fixed PIVOT categories and their generated columns.</summary>
public sealed class PivotFixedTests
{
    /// <summary>Expected number of groups.</summary>
    private const int Two = 2;

    /// <summary>A total of two units.</summary>
    private const decimal TwoUnits = 2M;

    /// <summary>A total of three units.</summary>
    private const decimal ThreeUnits = 3M;

    /// <summary>A total of four units.</summary>
    private const decimal FourUnits = 4M;

    /// <summary>A total of five units.</summary>
    private const decimal FiveUnits = 5M;

    /// <summary>Aggregates each requested category separately for each retained key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplicitCategoriesSumByKey()
    {
        const string sql = "PIVOT (VALUES ('x','a',2), ('x','a',3), ('x','b',4), ('y','b',2)) t(id,category,n) "
            + "ON category IN ('a','b') USING SUM(n) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo("x");
        await Assert.That(rows[0]["a"]).IsEqualTo(FiveUnits);
        await Assert.That(rows[0]["b"]).IsEqualTo(FourUnits);
        await Assert.That(rows[1]["id"]).IsEqualTo("y");
        await Assert.That(rows[1]["a"]).IsNull();
        await Assert.That(rows[1]["b"]).IsEqualTo(TwoUnits);
    }

    /// <summary>Produces zero counts for categories absent from a group.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingCategoryCountIsZero()
    {
        const string sql = "PIVOT (VALUES ('x','a',1), ('x','a',2), ('y','b',3)) t(id,category,n) "
            + "ON category IN ('a','b') USING COUNT(n) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const long two = 2L;
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["a"]).IsEqualTo(two);
        await Assert.That(rows[0]["b"]).IsEqualTo(0L);
        await Assert.That(rows[1]["a"]).IsEqualTo(0L);
        await Assert.That(rows[1]["b"]).IsEqualTo(1L);
    }

    /// <summary>Uses aliases for the generated category columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CategoryAliasesNameColumns()
    {
        const string sql = "PIVOT (VALUES ('a',2), ('b',3)) t(category,n) "
            + "ON category IN ('a' AS alpha, 'b' AS beta) USING SUM(n)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["alpha"]).IsEqualTo(TwoUnits);
        await Assert.That(row["beta"]).IsEqualTo(ThreeUnits);
    }

    /// <summary>Reads pivoted columns through a common table expression and outer selection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommonTableExpressionAndOuterSelect()
    {
        const string sql = "WITH p AS (PIVOT (VALUES ('x','a',2), ('x','b',3)) t(id,category,n) "
            + "ON category IN ('a','b') USING SUM(n)) SELECT b, a FROM p WHERE id = 'x'";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo(TwoUnits);
        await Assert.That(row["b"]).IsEqualTo(ThreeUnits);
    }

    /// <summary>Supports the FROM source PIVOT aggregate FOR syntax.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FromPivotSyntax()
    {
        const string sql = "SELECT id, a, b FROM (VALUES ('x','a',2), ('x','b',3)) t(id,category,n) "
            + "PIVOT (SUM(n) FOR category IN ('a','b'))";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo("x");
        await Assert.That(row["a"]).IsEqualTo(TwoUnits);
        await Assert.That(row["b"]).IsEqualTo(ThreeUnits);
    }

    /// <summary>Matches numeric category values without converting the input to text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericCategories()
    {
        const string sql = "PIVOT (VALUES (1,2), (2,3)) t(category,n) ON category IN (1,2) USING SUM(n)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["1"]).IsEqualTo(TwoUnits);
        await Assert.That(row["2"]).IsEqualTo(ThreeUnits);
    }
}

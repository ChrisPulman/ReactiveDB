// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL product reductions.</summary>
public sealed class ProductTests
{
    /// <summary>Expected product of two and three.</summary>
    private const double Six = 6.0;

    /// <summary>Expected repeated product.</summary>
    private const double Twelve = 12.0;

    /// <summary>Expected product of one through four.</summary>
    private const double TwentyFour = 24.0;

    /// <summary>Product result column.</summary>
    private const string Value = "value";

    /// <summary>Filtered result column.</summary>
    private const string Filtered = "filtered";

    /// <summary>Previous-frame result column.</summary>
    private const string Prior = "prior";

    /// <summary>Checks double output, null handling, distinct values and filters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GlobalDistinctAndFilter()
    {
        const string sql = "SELECT product(v) AS value, product(DISTINCT v) AS distinct_value, "
            + "product(v) FILTER (WHERE v > 2) AS filtered, product(v) FILTER (WHERE FALSE) AS none "
            + "FROM (VALUES (2),(2),(3),(NULL)) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Value]).IsTypeOf<double>();
        await Assert.That(row[Value]).IsEqualTo(Twelve);
        await Assert.That(row["distinct_value"]).IsEqualTo(Six);
        const double three = 3.0;
        await Assert.That(row[Filtered]).IsEqualTo(three);
        await Assert.That(row["none"]).IsNull();
    }

    /// <summary>Computes independent products for each group, including zero and negative values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Groups()
    {
        const string sql = "SELECT g, product(v) AS value FROM (VALUES ('a',-2),('a',3),('a',NULL),('b',0),('b',9)) t(g,v) GROUP BY g ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][Value]).IsEqualTo(-Six);
        await Assert.That(rows[1][Value]).IsEqualTo(0.0);
    }

    /// <summary>Returns null for empty or all-null input, and double for a singleton.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndSingleton()
    {
        var snapshot = new Database().Current;
        var empty = await snapshot.QuerySql("SELECT product(i) AS value FROM range(0) t(i)", CancellationToken.None).SingleAsync();
        await Assert.That(empty[Value]).IsNull();
        var nulls = await snapshot.QuerySql("SELECT product(v) AS value FROM (VALUES (NULL),(NULL)) t(v)", CancellationToken.None).SingleAsync();
        await Assert.That(nulls[Value]).IsNull();
        var one = await snapshot.QuerySql("SELECT product(v) AS value FROM (VALUES (NULL),(2)) t(v)", CancellationToken.None).SingleAsync();
        await Assert.That(one[Value]).IsTypeOf<double>();
        const double two = 2.0;
        await Assert.That(one[Value]).IsEqualTo(two);
    }

    /// <summary>Checks signs and a zero after overflow without visiting the entire progression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeRanges()
    {
        await GroupingAssertions.CheckAsync("SELECT product(i) FROM range(1,10000000000) t(i)", [[double.PositiveInfinity]]);
        await GroupingAssertions.CheckAsync("SELECT product(i) FROM range(-1,-10000000000,-1) t(i)", [[double.NegativeInfinity]]);
        await GroupingAssertions.CheckAsync("SELECT product(i) FROM range(-999,999,2) t(i)", [[double.PositiveInfinity]]);
        await GroupingAssertions.CheckAsync("SELECT product(i) FROM range(-3,0) t(i)", [[-Six]]);
        var result = await new Database().Current.QuerySql("SELECT product(i) AS value FROM range(999, -1, -1) t(i)", CancellationToken.None).SingleAsync();
        await Assert.That(double.IsNaN((double)result[Value]!)).IsTrue();
    }

    /// <summary>Checks ascending, descending, empty and zero-containing series.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Series()
    {
        var snapshot = new Database().Current;
        const string ascending = "SELECT product(i) AS value FROM range(1,5) t(i)";
        const string descending = "SELECT product(i) AS value FROM range(4,0,-1) t(i)";
        const string zero = "SELECT product(i) AS value FROM range(5) t(i)";
        await Assert.That((await snapshot.QuerySql(ascending, CancellationToken.None).SingleAsync())[Value]).IsEqualTo(TwentyFour);
        await Assert.That((await snapshot.QuerySql(descending, CancellationToken.None).SingleAsync())[Value]).IsEqualTo(TwentyFour);
        await Assert.That((await snapshot.QuerySql(zero, CancellationToken.None).SingleAsync())[Value]).IsEqualTo(0.0);
    }

    /// <summary>Recomputes products in sliding frames with distinct and filter options.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const string sql = "SELECT id, product(v) OVER (PARTITION BY g ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS value, "
            + "product(v) OVER (PARTITION BY g ORDER BY id ROWS BETWEEN 1 PRECEDING AND 1 PRECEDING) AS prior, "
            + "product(DISTINCT v) FILTER (WHERE v > 1) OVER (PARTITION BY g ORDER BY id) AS filtered "
            + "FROM (VALUES (1,'a',NULL),(2,'a',2),(3,'a',2),(4,'a',3),(5,'a',0),(6,'b',NULL)) t(id,g,v) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][Value]).IsNull();
        const double two = 2.0;
        const double four = 4.0;
        await Assert.That(rows[1][Value]).IsEqualTo(two);
        await Assert.That(rows[2][Value]).IsEqualTo(four);
        await Assert.That(rows[3][Value]).IsEqualTo(Six);
        await Assert.That(rows[4][Value]).IsEqualTo(0.0);
        await Assert.That(rows[5][Value]).IsNull();
        await Assert.That(rows[0][Prior]).IsNull();
        await Assert.That(rows[1][Prior]).IsNull();
        await Assert.That(rows[2][Prior]).IsEqualTo(two);
        await Assert.That(rows[0][Filtered]).IsNull();
        await Assert.That(rows[2][Filtered]).IsEqualTo(two);
        await Assert.That(rows[3][Filtered]).IsEqualTo(Six);
    }

    /// <summary>Accepts very wide integers and shares behavior across list reductions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HugeIntegersAndLists()
    {
        const string sql = "SELECT product(CAST(i AS HUGEINT)) AS value FROM range(1,4) t(i)";
        var snapshot = new Database().Current;
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[Value]).IsTypeOf<double>();
        await Assert.That(row[Value]).IsEqualTo(Six);
        const string wide = "SELECT product(CAST('18446744073709551616' AS HUGEINT)) AS value FROM range(1) t(i)";
        var wideRow = await snapshot.QuerySql(wide, CancellationToken.None).SingleAsync();
        const double beyondLong = 18446744073709551616.0;
        await Assert.That(wideRow[Value]).IsEqualTo(beyondLong);
        const string lists = "SELECT list_product([CAST(2 AS HUGEINT),NULL,CAST(3 AS HUGEINT)]) AS value, "
            + "list_aggregate([2,3], 'product') AS named, list_product([]) AS empty, list_product([NULL]) AS all_null, "
            + "list_product(NULL) AS missing, list_product([0,2]) AS zero_value";
        var listRow = await snapshot.QuerySql(lists, CancellationToken.None).SingleAsync();
        await Assert.That(listRow[Value]).IsTypeOf<double>();
        await Assert.That(listRow[Value]).IsEqualTo(Six);
        await Assert.That(listRow["named"]).IsEqualTo(Six);
        await Assert.That(listRow["empty"]).IsNull();
        await Assert.That(listRow["all_null"]).IsNull();
        await Assert.That(listRow["missing"]).IsNull();
        await Assert.That(listRow["zero_value"]).IsEqualTo(0.0);
    }

    /// <summary>Follows floating-point multiplication for small magnitudes and explicit zeros.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnderflowAndZero()
    {
        const string sql = "SELECT product(v) AS value FROM (VALUES (1e-200),(1e-200)) t(v)";
        var snapshot = new Database().Current;
        var tiny = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(tiny[Value]).IsEqualTo(0.0);
        var zero = await snapshot.QuerySql("SELECT product(v) AS value FROM (VALUES (-2.0),(0.0),(3.0)) t(v)", CancellationToken.None).SingleAsync();
        await Assert.That(zero[Value]).IsEqualTo(0.0);
    }
}

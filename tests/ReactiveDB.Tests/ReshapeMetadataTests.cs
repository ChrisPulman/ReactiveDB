// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies schema and text comparison policies across row and column reshaping.</summary>
public sealed class ReshapeMetadataTests
{
    /// <summary>Source with independent group and category policies.</summary>
    private const string Source = "(SELECT city COLLATE nocase AS city, kind COLLATE noaccent AS kind FROM (VALUES ('York','é'),('YORK','e')) t(city,kind))";

    /// <summary>Declaration field shared by DESCRIBE and SUMMARIZE.</summary>
    private const string TypeField = "column_type";

    /// <summary>Expected size of a folded pair.</summary>
    private const long Pair = 2;

    /// <summary>Checks fixed and discovered category domains and inherited group equality.</summary>
    /// <param name="axis">Category expression.</param>
    /// <param name="label">Expected first spelling or explicit category.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("kind", "é")]
    [Arguments("kind IN ('e')", "e")]
    public async Task PivotPolicies(string axis, string label)
    {
        var sql = $"SELECT * FROM (PIVOT {Source} ON {axis} USING COUNT(*) GROUP BY city) p WHERE city = 'york'";
        var row = await new Database().Current.QuerySql(sql, default).SingleAsync();
        await Assert.That(row["city"]).IsEqualTo("York");
        await Assert.That(row[label]).IsEqualTo(Pair);
    }

    /// <summary>Each grouped column uses its own policy for hashing and outer predicates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeGroups()
    {
        const string sql = $"SELECT total FROM (PIVOT {Source} USING COUNT(*) AS total GROUP BY city, kind) p WHERE city = 'york' AND kind = 'e'";
        var row = await new Database().Current.QuerySql(sql, default).SingleAsync();
        await Assert.That(row["total"]).IsEqualTo(Pair);
    }

    /// <summary>Rejects aliases that would place equal category values into different columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EquivalentCategories()
    {
        var db = new Database();
        const string sql = $"PIVOT {Source} ON kind IN ('é' AS first_kind,'e' AS second_kind)";
        await Assert.That(async () => await db.Current.QuerySql(sql, default).AnyAsync()).Throws<FormatException>();
    }

    /// <summary>Unpivoted text retains its policy in outer comparisons and duplicate elimination.</summary>
    /// <param name="sql">Query with inherited or expression-local comparison rules.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT DISTINCT v FROM (UNPIVOT (SELECT 'A' COLLATE nocase AS a, 'a' AS b) ON a,b INTO NAME k VALUE v) u")]
    [Arguments("SELECT DISTINCT v FROM (UNPIVOT (SELECT 'A' AS a, 'a' AS b) ON a COLLATE nocase,b INTO NAME k VALUE v) u")]
    [Arguments("SELECT v FROM (UNPIVOT (SELECT 'York' COLLATE nocase AS city, 1 AS a) ON a INTO NAME k VALUE v) u WHERE city = 'york'")]
    public async Task UnpivotPolicies(string sql)
    {
        var rows = await new Database().Current.QuerySql(sql, default).CountAsync();
        await Assert.That(rows).IsEqualTo(1);
    }

    /// <summary>Multiple retained fields and output positions preserve independent policies.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultiplePositions()
    {
        const string sql = "SELECT DISTINCT x, y FROM (UNPIVOT (SELECT 'A' COLLATE nocase AS a, 'é' COLLATE noaccent AS b, "
            + "'a' AS c, 'e' AS d, 'Site' COLLATE nocase AS site, 'à' COLLATE noaccent AS region) "
            + "ON (a,b),(c,d) INTO NAME k VALUE x,y) u WHERE site = 'site' AND region = 'a'";
        var row = await new Database().Current.QuerySql(sql, default).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo("A");
        await Assert.That(row["y"]).IsEqualTo("é");
    }

    /// <summary>Conflicting policies fail at binding even without any rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncompatiblePolicies()
    {
        const string sql = "UNPIVOT (SELECT 'a' COLLATE nocase AS a, 'b' COLLATE noaccent AS b WHERE FALSE) ON a,b";
        var db = new Database();
        var failure = await Assert.That(async () => await db.Current.QuerySql(sql, default).AnyAsync()).Throws<FormatException>();
        await Assert.That(failure!.Message).Contains("Conflicting collations");
    }

    /// <summary>Retained struct columns still expose named fields after moving other columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RetainedStruct()
    {
        const string sql = "SELECT info.x AS x, other.y AS y FROM (UNPIVOT (SELECT 1 AS a, struct_pack(x := 1) AS info, struct_pack(y := 1) AS other) ON a INTO NAME k VALUE v) u";
        var row = await new Database().Current.QuerySql(sql, default).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo(1);
        await Assert.That(row["y"]).IsEqualTo(1);
    }

    /// <summary>Unknown measure types remain open for inference after category discovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicMeasureInference()
    {
        const string query = "PIVOT (VALUES ('a',1),('a',3)) t(k,n) ON k USING MEDIAN(n)";
        var snapshot = new Database().Current;
        var field = await snapshot.QuerySql($"DESCRIBE {query}", default).SingleAsync();
        await Assert.That(field["column_name"]).IsEqualTo("a");
        await Assert.That(field[TypeField]).IsNull();
        var summary = await snapshot.QuerySql($"SUMMARIZE {query}", default).SingleAsync();
        await Assert.That(summary["min"]).IsEqualTo("2");
        await Assert.That(summary[TypeField]).IsNotNull();
    }

    /// <summary>Repeats the complete measure schema for every declared category before scanning.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyPivotSchema()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings (site BIGINT, kind VARCHAR, n INTEGER)", default);
        const string sql = "DESCRIBE PIVOT readings ON kind IN ('a','b') USING SUM(n) AS total, COUNT(*) AS samples GROUP BY site";
        var rows = await db.Current.QuerySql(sql, default).ToArrayAsync();
        var types = Array.ConvertAll(rows, static row => (string)row[TypeField]!);
        await Assert.That(string.Join(',', types)).IsEqualTo("BIGINT,HUGEINT,BIGINT,HUGEINT,BIGINT");
    }
}

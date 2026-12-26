// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks catalog-defined SQL types in expressions and dependent objects.</summary>
public sealed class SqlNamedTypeUsageTests
{
    /// <summary>Enum comparisons and sorting follow declaration order, and reject invalid values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EnumOrderAndConversion()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await SetupAsync(db, "CREATE TYPE priority AS ENUM ('medium', 'low', 'high'); CREATE TABLE jobs (id INT, p priority); INSERT INTO jobs VALUES (1, 'high'), (2, 'medium'), (3, 'low')");

        await Assert.That(await ReadAsync(db.Current, "SELECT CAST(p AS VARCHAR) FROM jobs ORDER BY p")).IsEqualTo("medium,low,high");
        await Assert.That(await ReadAsync(db.Current, "SELECT id FROM jobs WHERE p > CAST('medium' AS priority) ORDER BY p")).IsEqualTo("3,1");
        await Assert.That(await ReadAsync(db.Current, "SELECT enum_code(p) FROM jobs ORDER BY p")).IsEqualTo("0,1,2");
        await Assert.That(await ReadAsync(db.Current, "SELECT CAST(CAST('low' AS priority) AS VARCHAR)")).IsEqualTo("low");
        await Assert.That(await ReadAsync(db.Current, "SELECT CAST('low' AS priority) = CAST('low' AS priority)")).IsEqualTo("True");
        _ = await db.ExecuteSqlAsync("CREATE TYPE other_priority AS ENUM ('medium', 'low', 'high')", token);
        await Assert.That(async () => await ReadAsync(db.Current, "SELECT CAST('low' AS priority) = CAST('low' AS other_priority)")).Throws<Exception>();

        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO jobs VALUES (4, 'unknown')", token)).Throws<Exception>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await ReadAsync(db.Current, "SELECT CAST('unknown' AS priority)")).Throws<Exception>();
        await Assert.That(await ReadAsync(db.Current, "SELECT id FROM jobs ORDER BY id")).IsEqualTo("1,2,3");
    }

    /// <summary>Enum columns keep their order when groups, sorting, sets and windows have a memory limit.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Labels or values in result order.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT p AS v FROM jobs GROUP BY p ORDER BY v", "medium,low,high")]
    [Arguments("SELECT p, count(*) AS v FROM jobs GROUP BY p ORDER BY p", "1,1,2")]
    [Arguments("SELECT DISTINCT p AS v FROM jobs ORDER BY v DESC", "high,low,medium")]
    [Arguments("SELECT p AS v FROM jobs UNION SELECT p FROM jobs ORDER BY v", "medium,low,high")]
    [Arguments("SELECT sum(id) OVER (ORDER BY p, id) AS v, id FROM jobs ORDER BY id", "6,2,5,10")]
    [Arguments("SELECT u AS v FROM urgent GROUP BY u", "now")]
    public async Task EnumValuesFollowMemoryLimits(string sql, string expected)
    {
        var db = new Database();
        await SetupAsync(db, "CREATE TYPE priority AS ENUM ('medium', 'low', 'high'); CREATE TABLE jobs (id INT, p priority); "
            + "INSERT INTO jobs VALUES (1, 'high'), (2, 'medium'), (3, 'low'), (4, 'high'); "
            + "CREATE SCHEMA other; CREATE TYPE other.urgency AS ENUM ('now'); CREATE TABLE urgent (u other.urgency); INSERT INTO urgent VALUES ('now')");
        await using var connection = new DatabaseConnection(db);
        _ = await connection.ExecuteSqlAsync("SET query_memory_bytes = 1000000", CancellationToken.None);
        var values = new List<string?>();
        await foreach (var row in connection.QuerySql(sql, CancellationToken.None))
        {
            values.Add(row["v"]?.ToString());
        }

        await Assert.That(string.Join(',', values)).IsEqualTo(expected);
    }

    /// <summary>Batches and scripts accept a type of another schema that they create themselves.</summary>
    /// <param name="sql">Statements after the declaration.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("CREATE TABLE a (u other.urgency)")]
    [Arguments("CREATE TABLE a (u other.urgency[], s STRUCT(k other.urgency))")]
    [Arguments("CREATE TABLE a (id INTEGER CHECK (CAST('now' AS other.urgency) IS NOT NULL))")]
    [Arguments("ALTER TABLE t ADD COLUMN u other.urgency")]
    [Arguments("CREATE TABLE a AS SELECT CAST(w AS other.urgency) AS u FROM t")]
    [Arguments("CREATE VIEW v AS SELECT CAST(w AS other.urgency) AS u FROM t")]
    [Arguments("UPDATE t SET w = CAST(CAST('later' AS other.urgency) AS VARCHAR)")]
    [Arguments("DELETE FROM t WHERE CAST(w AS other.urgency) = CAST('now' AS other.urgency)")]
    [Arguments("CREATE TABLE other.urgency (id INTEGER); INSERT INTO other.urgency VALUES (1); CREATE TABLE f (u other.urgency)")]
    public async Task QualifiedTypesInScripts(string sql)
    {
        const string setup = "CREATE SCHEMA other; CREATE TYPE other.urgency AS ENUM ('now', 'later'); CREATE TABLE t (id INTEGER, w VARCHAR); INSERT INTO t VALUES (1, 'now'); ";
        var batch = new Database();
        await SetupAsync(batch, setup + sql);
        await Assert.That(batch.Current.Definitions.Types.Count).IsEqualTo(1);

        var script = new Database();
        await using var connection = new DatabaseConnection(script);
        _ = await connection.ExecuteScriptAsync(setup + sql, CancellationToken.None);
        await Assert.That(script.Current.Definitions.Types.Count).IsEqualTo(1);
    }

    /// <summary>Aliases convert scalar values and structural declarations accept equivalent shapes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AliasAndStructuralAssignments()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await SetupAsync(db, "CREATE TYPE quantity AS INTEGER; CREATE TYPE point AS STRUCT(x INTEGER, y INTEGER); "
            + "CREATE TYPE other_point AS STRUCT(x INTEGER, y INTEGER); CREATE TABLE points (n quantity, p point, q other_point)");
        _ = await db.ExecuteSqlAsync("INSERT INTO points VALUES ('2', struct_pack(y := 4, x := 3), struct_pack(x := 5, y := 6))", token);
        _ = await db.ExecuteSqlAsync("UPDATE points SET p = q", token);
        var row = await db.Current.QuerySql("SELECT n, p.x AS x, p.y AS y FROM points", token).SingleAsync(token);
        const int quantity = 2;
        const int x = 5;
        const int y = 6;
        await Assert.That(row["n"]).IsEqualTo(quantity);
        await Assert.That(row["x"]).IsEqualTo(x);
        await Assert.That(row["y"]).IsEqualTo(y);
        await Assert.That(await ReadAsync(db.Current, "SELECT CAST('7' AS quantity)")).IsEqualTo("7");

        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO points VALUES ('bad', struct_pack(x := 1, y := 2), struct_pack(x := 1, y := 2))", token)).Throws<Exception>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO points VALUES (1, struct_pack(x := 1), struct_pack(x := 1, y := 2))", token)).Throws<Exception>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(await ReadAsync(db.Current, "SELECT n FROM points")).IsEqualTo("2");
    }

    /// <summary>Views, macros and generated columns use named-type conversion and reject invalid labels.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DependentExpressions()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await SetupAsync(db, "CREATE TYPE mood AS ENUM ('quiet', 'active'); CREATE MACRO as_mood(x) AS CAST(x AS mood); "
            + "CREATE TABLE states (id INT, label VARCHAR, value mood GENERATED ALWAYS AS (as_mood(label)) VIRTUAL); CREATE VIEW state_view AS SELECT id, value FROM states");
        _ = await db.ExecuteSqlAsync("INSERT INTO states (id, label) VALUES (1, 'active')", token);
        await Assert.That(await ReadAsync(db.Current, "SELECT CAST(value AS VARCHAR) FROM state_view")).IsEqualTo("active");
        await Assert.That(await ReadAsync(db.Current, "SELECT enum_code(as_mood('quiet'))")).IsEqualTo("0");
        await Assert.That(async () => await ReadAsync(db.Current, "SELECT as_mood('missing')")).Throws<Exception>();
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO states (id, label) VALUES (2, 'missing')", token)).Throws<Exception>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(await ReadAsync(db.Current, "SELECT id FROM state_view")).IsEqualTo("1");
    }

    /// <summary>Deferred metadata remains bound to its source snapshot after cascade and early disposal.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DeferredSnapshotTypes()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await SetupAsync(db, "CREATE TYPE severity AS ENUM ('urgent', 'low'); CREATE TYPE levels AS severity[]; CREATE TABLE alerts (s severity, history levels)");
        var description = db.Current.QuerySql("DESCRIBE alerts", token);
        _ = await db.ExecuteSqlAsync("DROP TYPE severity CASCADE", token);
        await Assert.That((await description.FirstAsync(token))["column_type"]).IsEqualTo("severity");
        await Assert.That((await description.LastAsync(token))["column_type"]).IsEqualTo("levels");
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP TYPE levels", token)).Throws<KeyNotFoundException>();
    }

    /// <summary>CTAS carries named enum identity into the new table, including an empty input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CreateTableAsPreservesNamedType()
    {
        var db = new Database();
        var token = CancellationToken.None;
        await SetupAsync(db, "CREATE TYPE mood AS ENUM ('quiet', 'active'); CREATE TABLE source (v mood); INSERT INTO source VALUES ('active'); "
            + "CREATE TABLE copy AS SELECT v FROM source; CREATE TABLE empty_copy AS SELECT v FROM source WHERE false");
        await Assert.That(await ReadAsync(db.Current, "SELECT enum_code(v) FROM copy")).IsEqualTo("1");
        _ = await db.ExecuteSqlAsync("INSERT INTO empty_copy VALUES ('quiet')", token);
        await Assert.That(await ReadAsync(db.Current, "SELECT enum_code(v) FROM empty_copy")).IsEqualTo("0");
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO copy VALUES ('missing')", token)).Throws<Exception>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO empty_copy VALUES ('missing')", token)).Throws<Exception>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }
}

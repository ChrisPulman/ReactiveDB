// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declarations for aggregate names, JSON structures and paths that depend on the row.</summary>
public sealed class DynamicResultTypeTests
{
    /// <summary>The declared type does not depend on the rows, and every value is stored.</summary>
    /// <param name="expression">Expression with a dynamic operand.</param>
    /// <param name="type">Declared result type.</param>
    /// <param name="expected">Stored values as JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("list_aggregate(l, op)", "VARIANT", "3|[3]")]
    [Arguments("array_aggr(l, lower('MAX'), 1)", "VARIANT", "[2]|[3]")]
    [Arguments("coalesce(list_aggregate(l, op), i)", "VARIANT", "3|[3]")]
    [Arguments("coalesce(list_aggregate(l, op), 'x')", "VARIANT", "3|[3]")]
    [Arguments("array_to_string(ls, '-')", "VARCHAR", "\"a-b\"|\"c\"")]
    [Arguments("array_to_string_comma_default(l)", "VARCHAR", "\"1,2\"|\"3\"")]
    [Arguments("from_json(doc, sch)", "VARIANT", "{\"a\":2}|{\"b\":[1]}")]
    [Arguments("json_transform_strict(doc, concat('{\"a\":', '\"BIGINT\"}'))", "VARIANT", "{\"a\":2}|{\"a\":2}")]
    [Arguments("from_json(doc, '{}')", "VARIANT", "{}|{}")]
    [Arguments("from_json(doc, '{\"a b\":\"INTEGER\"}')", "VARIANT", "{\"a b\":null}|{\"a b\":null}")]
    [Arguments("json_transform(doc, NULL)", "VARIANT", "null|null")]
    [Arguments("json_keys(doc, p)", "VARIANT[]", "[\"a\",\"b\"]|[[],[]]")]
    [Arguments("json_keys(doc, ps)", "VARIANT[][]", "[[\"a\",\"b\"]]|[[[],[]]]")]
    [Arguments("json_keys(doc, ['$', '$.*'])", "VARIANT[][]", "[[\"a\",\"b\"],[[],[]]]|[[\"a\",\"b\"],[[],[]]]")]
    [Arguments("json_keys(doc, list_aggregate([p], 'quantile_disc', 0))", "VARIANT", "[\"a\",\"b\"]|[[],[]]")]
    [Arguments("json_keys(doc, list_aggregate([p], lower('MAX')))", "VARIANT", "[\"a\",\"b\"]|[[],[]]")]
    [Arguments("json_exists(doc, ['$', '$.*'])", "VARIANT[]", "[true,[true,true]]|[true,[true,true]]")]
    [Arguments("json_extract_string(doc, ['$.a', '$.*'])", "VARIANT[]", "[\"2\",[\"2\",\"[1]\"]]|[\"2\",[\"2\",\"[1]\"]]")]
    public async Task DynamicOperandsKeepOneType(string expression, string type, string expected)
    {
        var database = await BoundTypeAssertions.CheckAsync(expression, type);
        await Assert.That(await BoundTypeAssertions.TextAsync(database, "to_json(v)", BoundTypeAssertions.Populated)).IsEqualTo(expected);
    }

    /// <summary>A literal name with a fixed result keeps its type when the list elements have none.</summary>
    /// <param name="name">Literal aggregate name.</param>
    /// <param name="type">Declared result type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("count", "BIGINT")]
    [Arguments("string_agg", "VARCHAR")]
    [Arguments("bool_and", null)]
    [Arguments("max", null)]
    public async Task LiteralNameWithUnknownElements(string name, string? type)
    {
        Func<int, object?> list = static _ => throw new InvalidOperationException("Binding evaluated a row.");
        var read = SqlListAggregate.Bind("LIST_AGGREGATE", [list, new SqlLiteralReader<int>(name).Read]);
        await Assert.That(SqlTypeInspection.Declaration(read!)).IsEqualTo(type);
    }

    /// <summary>Direct and derived queries keep the original values, so existing expressions still work.</summary>
    /// <param name="expression">Expression over the dynamic result.</param>
    /// <param name="expected">Result for the numeric row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("v + 1", "4")]
    [Arguments("v > 2", "True")]
    [Arguments("coalesce(v, 0)", "3")]
    [Arguments("coalesce(0, v)", "0")]
    [Arguments("CASE WHEN v = 3 THEN i ELSE v END", "1")]
    [Arguments("CAST(v AS BIGINT)", "3")]
    [Arguments("typeof(v)", "VARIANT")]
    public async Task DerivedExpressionsStillWork(string expression, string expected)
    {
        var database = await BoundTypeAssertions.SourceAsync();
        var actual = await BoundTypeAssertions.TextAsync(database, expression, "(SELECT id, i, list_aggregate(l, op) AS v FROM t WHERE id = 1) q");
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Set operations declare a variant when one side is dynamic, and joins compare the original values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SetsAndJoinsAcceptDynamicValues()
    {
        var token = CancellationToken.None;
        var database = await BoundTypeAssertions.SourceAsync();
        foreach (var source in new[] { "blank", "t" })
        {
            _ = await database.ExecuteSqlAsync($"CREATE TABLE u_{source} AS SELECT list_aggregate(l, op) AS v FROM {source} UNION ALL SELECT i FROM {source}", token);
            _ = await database.ExecuteSqlAsync($"CREATE TABLE r_{source} AS SELECT i AS v FROM {source} UNION ALL SELECT list_aggregate(l, op) FROM {source}", token);
            var sql = $"SELECT count(*) AS n FROM pragma_table_info('u_{source}') a JOIN pragma_table_info('r_{source}') b USING (type) WHERE type = 'VARIANT'";
            var types = await database.Current.QuerySql(sql, token).SingleAsync();
            await Assert.That(types["n"]).IsEqualTo(1L);
        }

        const string join = "SELECT v FROM (SELECT list_aggregate(l, op) AS v FROM t WHERE id = 1) q JOIN (SELECT 3 AS v) k USING (v)";
        const decimal match = 3M;
        await Assert.That((await database.Current.QuerySql(join, token).SingleAsync())["v"]).IsEqualTo(match);
    }

    /// <summary>A histogram accepts dynamic observations with declared boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HistogramAcceptsDynamicObservations()
    {
        var database = await BoundTypeAssertions.SourceAsync();
        var row = await database.Current.QuerySql("SELECT to_json(histogram(list_aggregate(l, op), [1, 5])) AS v FROM t WHERE id = 1", CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo("{\"1\":0,\"5\":1}");
    }

    /// <summary>Invalid names, structures and unsupported variant payloads fail without publishing a table.</summary>
    /// <param name="expression">Failing expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("list_aggregate(l, s)")]
    [Arguments("list_aggregate(l, NULL)")]
    [Arguments("list_aggregate(l, lower('HISTOGRAM'))")]
    [Arguments("from_json(doc, s)")]
    [Arguments("from_json('\"2 days\"', concat('\"INTER', 'VAL\"'))")]
    [Arguments("json_extract_string(doc, p)")]
    public async Task InvalidRowsPublishNothing(string expression)
    {
        var token = CancellationToken.None;
        var database = await BoundTypeAssertions.SourceAsync();
        await Assert.That(async () => await database.ExecuteSqlAsync($"CREATE TABLE failed AS SELECT {expression} AS v FROM t", token)).Throws<FormatException>();
        await Assert.That(async () => await database.Current.QuerySql("SELECT * FROM failed", token).ToArrayAsync()).Throws<KeyNotFoundException>();
    }

    /// <summary>Declarations and values survive journal replay and a checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclarationsRecover()
    {
        using var root = new TransferRoot();
        var path = root.Combine("dynamic-types.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE src (id INTEGER, l INTEGER[], op VARCHAR, doc VARCHAR, sch VARCHAR, p VARCHAR)", token);
            const string query = "SELECT id, list_aggregate(l, op) AS total, from_json(doc, sch) AS reading, json_keys(doc, p) AS names, lag(id, 1, 0.5) OVER (ORDER BY id) AS prior FROM src";
            _ = await database.ExecuteSqlAsync($"CREATE TABLE no_rows AS {query}", token);
            const string values = "(1, [1, 2], 'sum', '{\"a\":\"2\"}', '{\"a\":\"INTEGER\"}', '$'), (2, [3], 'list', '{\"a\":\"2\"}', '{\"a\":\"VARCHAR\"}', '$.*')";
            _ = await database.ExecuteSqlAsync($"INSERT INTO src VALUES {values}", token);
            _ = await database.ExecuteSqlAsync($"CREATE TABLE stored AS {query}", token);
            await VerifyAsync(database.Current);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed.Current);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored.Current);
    }

    /// <summary>Checks both tables in one catalog version.</summary>
    /// <param name="snapshot">Snapshot to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        foreach (var table in new[] { "no_rows", "stored" })
        {
            var types = await snapshot.QuerySql($"SELECT string_agg(type, ', ' ORDER BY cid) AS v FROM pragma_table_info('{table}')", CancellationToken.None).SingleAsync();
            await Assert.That(types["v"]).IsEqualTo("INTEGER, VARIANT, VARIANT, VARIANT[], DECIMAL(28,1)");
        }

        await Assert.That(await TransferRoot.RowsAsync(snapshot, "SELECT * FROM no_rows")).IsEmpty();
        var rows = await snapshot.QuerySql("SELECT to_json(total) AS a, to_json(reading) AS b, to_json(names) AS c, prior FROM stored ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(' ', Array.ConvertAll(rows, static row => $"{row["a"]} {row["b"]} {row["c"]}")))
            .IsEqualTo("3 {\"a\":2} [\"a\"] [3] {\"a\":\"2\"} [[]]");
        const decimal prior = 1.0M;
        await Assert.That(rows[1]["prior"]).IsEqualTo(prior);
    }
}

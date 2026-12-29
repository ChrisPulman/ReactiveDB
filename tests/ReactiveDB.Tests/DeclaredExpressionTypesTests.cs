// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks the column types that CREATE TABLE AS takes from expressions.</summary>
public sealed class DeclaredExpressionTypesTests
{
    /// <summary>Source columns of every scalar and nested type.</summary>
    private const string Columns = "i INTEGER, b BIGINT, p INTEGER, n DECIMAL(10,2), d DOUBLE, r REAL, s VARCHAR, dt DATE, ts TIMESTAMP, iv INTERVAL, o BOOLEAN, "
        + "l INTEGER[], m MAP(VARCHAR, INTEGER), st STRUCT(a INTEGER, c VARCHAR), j JSON, bl BLOB, bt BIT, h HUGEINT, u UBIGINT";

    /// <summary>Column types of the created table.</summary>
    private const string ResultTypes = "SELECT type FROM pragma_table_info('result')";

    /// <summary>One row without nulls.</summary>
    private const string Values = "1, 2, 3, 4.25, 5.5, 1.5, 'abc', DATE '2020-01-02', TIMESTAMP '2020-01-02 03:04:05', INTERVAL 1 DAY, true, "
        + "[1, 2], MAP {'a': 1}, {'a': 1, 'c': 'x'}, '{\"a\":1}', 'ab'::BLOB, '0101'::BIT, 7, 8";

    /// <summary>Tables without and with values.</summary>
    private static readonly string[] Sources = ["blank", "t"];

    /// <summary>Every expression has the same type for an empty table and for a table with values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpressionsDeclareTheirType()
    {
        var database = await SourceAsync();
        var type = string.Empty;
        await foreach (var line in File.ReadLinesAsync(Path.Combine(Path.GetDirectoryName(LegacyFixtureTests.Fixture("legacy.dbrx"))!, "..", "Types", "declared-expressions.txt")))
        {
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                type = line["# ".Length..];
                continue;
            }

            foreach (var source in Sources)
            {
                _ = await database.ExecuteSqlAsync($"CREATE TABLE result AS SELECT {line} AS v FROM {source} t", CancellationToken.None);
                await Assert.That(await QueryAnswers.ReadAsync(database, ResultTypes)).IsEqualTo(type).Because($"{source}: {line}");
                _ = await database.ExecuteSqlAsync("DROP TABLE result", CancellationToken.None);
            }
        }
    }

    /// <summary>A value inserted later keeps its fraction although the source was empty.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptySourceKeepsLaterFractions()
    {
        var database = await SourceAsync();
        _ = await database.ExecuteSqlAsync("CREATE TABLE prices AS SELECT greatest(p, 1.5) AS v FROM blank", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO prices VALUES (2.7)", CancellationToken.None);
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT v FROM prices")).IsEqualTo("2.7");
    }

    /// <summary>An expression without one type is rejected for empty and filled tables, and a cast gives it a type.</summary>
    /// <param name="expression">Expression whose type depends on its values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("row(i, s)")]
    [Arguments("regexp_extract(s, '(a)(b)', ['x', 'y'])")]
    [Arguments("greatest(s, i)")]
    [Arguments("date_part(lower('YEAR'), dt)")]
    [Arguments("concat(l, s)")]
    [Arguments("sum(iv)")]
    [Arguments("array_pop_back(concat(l, s))")]
    [Arguments("list_quantile_cont(l, d)")]
    [Arguments("abs(greatest(s, i))")]
    public async Task UntypedExpressionsAskForCast(string expression)
    {
        var database = await SourceAsync();
        foreach (var source in Sources)
        {
            var create = $"CREATE TABLE result AS SELECT {expression} AS v FROM {source}";
            var error = await Assert.That(async () => await database.ExecuteSqlAsync(create, CancellationToken.None)).Throws<FormatException>();
            await Assert.That(error!.Message).IsEqualTo("Column 'v' has no declared type; use CAST to give its expression a type.");
        }

        _ = await database.ExecuteSqlAsync($"CREATE TABLE result AS SELECT CAST({expression} AS VARCHAR) AS v FROM blank", CancellationToken.None);
        await Assert.That(await QueryAnswers.ReadAsync(database, ResultTypes)).IsEqualTo("VARCHAR");
    }

    /// <summary>A path from a column that selects a list does not fit the scalar type of the expression.</summary>
    /// <param name="function">JSON function.</param>
    /// <param name="type">Declared type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json_extract", "JSON")]
    [Arguments("json_extract_string", "VARCHAR")]
    public async Task ListsDoNotBecomeText(string function, string type)
    {
        var database = await QueryAnswers.CreateAsync("CREATE TABLE t (path VARCHAR)", "INSERT INTO t VALUES ('$.*')");
        var create = $$"""CREATE TABLE result AS SELECT {{function}}('{"a":1}', path) AS v FROM t""";
        var error = await Assert.That(async () => await database.ExecuteSqlAsync(create, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(error!.Message).Contains($"has the type {type} but a value is a list; use CAST");
    }

    /// <summary>Application columns without an SQL type take it from their values and need at least one.</summary>
    /// <param name="query">Source query.</param>
    /// <param name="expected">Column types, or null when the statement fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT word, size FROM mapped", "VARCHAR|DECIMAL(28,1)")]
    [Arguments("SELECT m.word AS w FROM mapped m", "VARCHAR")]
    [Arguments("SELECT * FROM mapped", "VARCHAR|DECIMAL(28,1)|INTEGER")]
    [Arguments("SELECT word FROM mapped WHERE known > 5", null)]
    [Arguments("SELECT word || size AS v FROM mapped", null)]
    [Arguments("SELECT row(word, size) AS v FROM mapped", null)]
    public async Task MappedColumnsUseTheirValues(string query, string? expected)
    {
        var database = new Database();
        const decimal half = 0.5M;
        const int last = 2;
        var definition = new TableDefinition<int, int>("mapped", static id => id)
            .WithColumn("word", static id => id == 1 ? null : "text")
            .WithColumn("size", static id => id + half)
            .WithColumn("known", static id => id);
        _ = await database.WriteAsync(async (tx, token) => _ = await tx.Create(definition).InsertAsync([1, last], token), CancellationToken.None);
        var create = $"CREATE TABLE result AS {query}";
        if (expected is null)
        {
            var error = await Assert.That(async () => await database.ExecuteSqlAsync(create, CancellationToken.None)).Throws<FormatException>();
            await Assert.That(error!.Message).Contains("use CAST");
            return;
        }

        _ = await database.ExecuteSqlAsync(create, CancellationToken.None);
        await Assert.That(await QueryAnswers.ReadAsync(database, ResultTypes)).IsEqualTo(expected);
    }

    /// <summary>Lists of a mapped column share one shape. Fixed widths that differ become variable, and mixed dimensions fail.</summary>
    /// <param name="first">List of the first row.</param>
    /// <param name="second">List of the second row.</param>
    /// <param name="expected">Column type, or null when the statement fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("array_value(1, 2)", "array_value(3, 4)", "INTEGER[2]")]
    [Arguments("array_value(1, 2)", "array_value(3)", "INTEGER[]")]
    [Arguments("[1]", "[[1]]", null)]
    [Arguments("[1]", "1", null)]
    [Arguments("0.5", "0.5::DECIMAL(38,30)", "DECIMAL(38,30)")]
    [Arguments("0.5::DECIMAL(38,30)", "0.5", "DECIMAL(38,30)")]
    public async Task MappedListsShareOneShape(string first, string second, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {first} AS a, {second} AS b", CancellationToken.None).SingleAsync();
        object?[] values = [row["a"], row["b"]];
        var database = new Database();
        var definition = new TableDefinition<int, int>("mapped", static id => id).WithColumn("v", id => values[id]);
        _ = await database.WriteAsync(async (tx, token) => _ = await tx.Create(definition).InsertAsync([0, 1], token), CancellationToken.None);
        const string create = "CREATE TABLE result AS SELECT v FROM mapped";
        if (expected is null)
        {
            await Assert.That(async () => await database.ExecuteSqlAsync(create, CancellationToken.None)).Throws<FormatException>();
            return;
        }

        _ = await database.ExecuteSqlAsync(create, CancellationToken.None);
        await Assert.That(await QueryAnswers.ReadAsync(database, ResultTypes)).IsEqualTo(expected);
    }

    /// <summary>Relations without bound types join, filter and group like other relations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RelationsWithoutTypesJoin()
    {
        var database = await QueryAnswers.CreateAsync("CREATE TABLE t (a INTEGER, b VARCHAR)", "INSERT INTO t VALUES (1, 'a')", "CREATE SEQUENCE numbers");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT d.column_name, t.a FROM (SUMMARIZE t) d JOIN t ON d.column_name = t.b")).IsEqualTo("a,1");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT d.column_name, t.a FROM t JOIN (SUMMARIZE t) d ON d.column_name = t.b")).IsEqualTo("a,1");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT t.a, u.a AS z FROM (SUMMARIZE t) d JOIN t ON d.column_name = t.b JOIN t u ON u.a = t.a")).IsEqualTo("1,1");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT column_name FROM (SUMMARIZE t) d WHERE column_name = 'a'")).IsEqualTo("a");
        const long budget = 1 << 20;
        using (new SqlStatementLimits.Scope(new() { QueryMemoryBytes = budget }))
        {
            await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT d.column_name, t.a FROM t JOIN (SUMMARIZE t) d ON d.column_name = t.b")).IsEqualTo("a,1");
        }

        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT column_name FROM (SUMMARIZE t) d WHERE column_name = 'a'")).IsEqualTo("a");
        await Assert.That(await database.ExecuteSqlAsync("DELETE FROM t WHERE a IN (SELECT nextval('numbers'))", CancellationToken.None)).IsEqualTo(1L);
        int[] inputs = [1];
        var columns = new Dictionary<string, Func<int, object?>> { ["v"] = static value => value };
        var row = await inputs.ToAsyncEnumerable().QuerySql("SELECT v, max(v) OVER (ORDER BY v) AS m FROM inputs GROUP BY v", columns).SingleAsync();
        await Assert.That(row["m"]).IsEqualTo(1);
    }

    /// <summary>Fixed result types agree with the published function catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FixedTypesMatchTheCatalog()
    {
        const int minimum = 100;
        var checks = 0;
        await foreach (var row in new Database().Current.QuerySql("SELECT function_name, return_type FROM reactivedb_functions() WHERE function_type = 'scalar'", CancellationToken.None))
        {
            var name = Convert.ToString(row["function_name"], CultureInfo.InvariantCulture)!;
            if (row["return_type"] is not string type || type.Contains("ANY", StringComparison.Ordinal) || !SqlFunctionType.Known.TryGetValue(name.ToUpperInvariant(), out var known))
            {
                continue;
            }

            checks++;
            await Assert.That(known).IsEqualTo(type).Because(name);
        }

        await Assert.That(checks).IsGreaterThan(minimum);
    }

    /// <summary>Creates an empty and a filled table with the same columns.</summary>
    /// <returns>Database with tables <c>blank</c> and <c>t</c>.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<Database> SourceAsync() =>
        QueryAnswers.CreateAsync($"CREATE TABLE blank ({Columns})", $"CREATE TABLE t ({Columns})", $"INSERT INTO t VALUES ({Values})");
}

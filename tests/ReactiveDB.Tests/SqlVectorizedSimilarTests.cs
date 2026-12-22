// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares regular expression selection across SQL execution paths.</summary>
public sealed class SqlVectorizedSimilarTests
{
    /// <summary>Nullable text schema.</summary>
    private const string Schema = "CREATE TABLE t (s VARCHAR)";

    /// <summary>Matches complete ordinal strings and propagates nulls through negation.</summary>
    /// <param name="predicate">Literal regular expression predicate.</param>
    /// <param name="count">Expected matching rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s SIMILAR TO 'abc'", 2L)]
    [Arguments("s NOT SIMILAR TO 'abc'", 8L)]
    [Arguments("s SIMILAR TO 'a'", 1L)]
    [Arguments("s SIMILAR TO '(abc|bc)'", 3L)]
    [Arguments("s NOT SIMILAR TO '(abc|bc)'", 7L)]
    [Arguments("s SIMILAR TO 'a.*'", 4L)]
    [Arguments("s NOT SIMILAR TO 'a.*'", 6L)]
    [Arguments("s SIMILAR TO ''", 1L)]
    [Arguments("s SIMILAR TO 'can''t'", 1L)]
    [Arguments("s SIMILAR TO 'é'", 1L)]
    [Arguments("s SIMILAR TO 'ABC'", 1L)]
    public async Task LiteralPatternsMatchRowEngine(string predicate, long count)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo($"c=Int64:{count};\n");
    }

    /// <summary>Preserves matching and unknown values across vector batch boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleBatches()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 5 = 0 THEN NULL WHEN i % 5 = 1 THEN 'abc' WHEN i % 5 = 2 THEN 'bc' WHEN i % 5 = 3 THEN 'abcd' ELSE 'ABC' END FROM range(5000) r(i)",
            CancellationToken.None);
        var matching = await SqlVectorizedFixture.AssertEquivalentAsync(database, "SELECT COUNT(*) AS c FROM t WHERE s SIMILAR TO '(abc|bc)'", SqlVectorizedFixture.FilteredAggregate);
        var remaining = await SqlVectorizedFixture.AssertEquivalentAsync(database, "SELECT COUNT(*) AS c FROM t WHERE s NOT SIMILAR TO '(abc|bc)'", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(matching).IsEqualTo("c=Int64:2000;\n");
        await Assert.That(remaining).IsEqualTo("c=Int64:2000;\n");
    }

    /// <summary>Invalid patterns fall back and throw only when evaluated against a non-null row.</summary>
    /// <param name="predicate">Invalid regular expression predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s SIMILAR TO '['")]
    [Arguments("s NOT SIMILAR TO '['")]
    public async Task InvalidPatternRetainsRowException(string predicate)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Schema, CancellationToken.None);
        var sql = $"SELECT COUNT(*) AS c FROM t WHERE {predicate}";
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.None);
        await Assert.That(empty).IsEqualTo("c=Int64:0;\n");
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (NULL)", CancellationToken.None);
        var nullOnly = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.None);
        await Assert.That(nullOnly).IsEqualTo("c=Int64:0;\n");
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES ('abc')", CancellationToken.None);

        try
        {
            foreach (var (lowered, mode) in new[] { (false, VectorExecution.Vector), (true, VectorExecution.Scalar), (true, VectorExecution.Vector) })
            {
                SqlVectorization.Enabled = lowered;
                SqlVectorization.Mode = mode;
                await Assert.That(async () => await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
            }
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }

    /// <summary>Creates values that distinguish full matches, case, Unicode and nulls.</summary>
    /// <returns>Input database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (NULL), ('abc'), ('ab'), ('a'), ('bc'), ('ABC'), (''), ('can''t'), ('é'), ('é'), ('abc')", CancellationToken.None);
        return database;
    }
}

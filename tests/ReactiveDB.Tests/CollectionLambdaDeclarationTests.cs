// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collection declarations derived from lambda bindings.</summary>
public sealed class CollectionLambdaDeclarationTests
{
    /// <summary>DESCRIBE's declaration column.</summary>
    private const string TypeColumn = "column_type";

    /// <summary>Projected result column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Expected transformed first element.</summary>
    private const long TransformedValue = 2;

    /// <summary>Expected retained filtered element.</summary>
    private const int FilteredValue = 3;

    /// <summary>Typed empty and all-null CTAS retain lambda output declarations.</summary>
    /// <param name="expression">Typed lambda projection.</param>
    /// <param name="expected">Result declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("list_filter(CAST(NULL AS VARCHAR[]), lambda x: true)", "VARCHAR[]")]
    [Arguments("list_filter(CAST(NULL AS INTEGER[2]), lambda x: x > 0)", "INTEGER[]")]
    [Arguments("list_transform(CAST(NULL AS INTEGER[]), lambda x: x)", "INTEGER[]")]
    [Arguments("list_transform(CAST(NULL AS INTEGER[]), lambda x, i: i)", "INTEGER[]")]
    [Arguments("list_transform(CAST(NULL AS INTEGER[]), lambda x: CAST(x AS BIGINT))", "BIGINT[]")]
    [Arguments("list_transform(CAST(NULL AS VARCHAR[]), lambda x: length(x))", "BIGINT[]")]
    [Arguments("list_transform(CAST(NULL AS INTEGER[][]), lambda xs: list_transform(xs, lambda x: x))", "INTEGER[][]")]
    [Arguments("list_reduce(CAST(NULL AS INTEGER[]), lambda a, x: CAST(a + x AS INTEGER))", "INTEGER")]
    [Arguments("list_reduce(CAST(NULL AS INTEGER[]), lambda a, x: CAST(a + x AS INTEGER), 0)", "INTEGER")]
    [Arguments("list_reduce(CAST(NULL AS INTEGER[]), lambda a, x: CAST(a + x AS INTEGER), NULL)", "INTEGER")]
    public async Task EmptyAndNullLambdaDeclarations(string expression, string expected)
    {
        var database = new Database();
        foreach (var predicate in new[] { "FALSE", "TRUE" })
        {
            _ = await database.ExecuteSqlAsync($"CREATE TABLE retained AS SELECT {expression} AS value WHERE {predicate}", CancellationToken.None);
            var schema = await database.Current.QuerySql("DESCRIBE retained", CancellationToken.None).SingleAsync();
            await Assert.That(schema[TypeColumn]).IsEqualTo(expected);
            var rows = await database.Current.QuerySql("SELECT value FROM retained", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(predicate == "TRUE" ? 1 : 0);
            foreach (var row in rows)
            {
                await Assert.That(row[ValueColumn]).IsNull();
            }

            _ = await database.ExecuteSqlAsync("DROP TABLE retained", CancellationToken.None);
        }
    }

    /// <summary>Declaration propagation preserves populated transform and filter values.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PopulatedLambdaValuesRemainCorrect()
    {
        var database = new Database();
        var transformed = await database.Current.QuerySql(
            "SELECT list_extract(list_transform(CAST([1, NULL, 3] AS INTEGER[]), lambda x: CAST(x + 1 AS BIGINT)), 1) AS value",
            CancellationToken.None).SingleAsync();
        await Assert.That(transformed[ValueColumn]).IsEqualTo(TransformedValue);
        var filtered = await database.Current.QuerySql("SELECT list_extract(list_filter(CAST([1, NULL, 3] AS INTEGER[]), lambda x: x > 1), 1) AS value", CancellationToken.None).SingleAsync();
        await Assert.That(filtered[ValueColumn]).IsEqualTo(FilteredValue);
    }

    /// <summary>Unknown and incompatible fold declarations preserve the original reader fallback.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReduceUnknownAndIncompatibleDeclarationsKeepFallback()
    {
        Func<int, object?> read = static value => value;
        Func<int, object?> unknown = static _ => null;
        var input = SqlDeclaredReader<int>.Bind(unknown, "INTEGER[]");
        Func<SqlLambda, object?> body = static _ => null;
        var integerBody = SqlDeclaredReader<SqlLambda>.Bind(body, "INTEGER");
        var widerBody = SqlDeclaredReader<SqlLambda>.Bind(body, "BIGINT");
        var widerSeed = SqlDeclaredReader<int>.Bind(unknown, "BIGINT");
        await Assert.That(ReferenceEquals(SqlLambda.BindReduce(read, unknown, integerBody, null), read)).IsTrue();
        await Assert.That(ReferenceEquals(SqlLambda.BindReduce(read, input, body, null), read)).IsTrue();
        await Assert.That(ReferenceEquals(SqlLambda.BindReduce(read, input, widerBody, null), read)).IsTrue();
        await Assert.That(ReferenceEquals(SqlLambda.BindReduce(read, input, integerBody, widerSeed), read)).IsTrue();
        await Assert.That(ReferenceEquals(SqlLambda.BindReduce(read, input, integerBody, unknown), read)).IsTrue();
    }
}

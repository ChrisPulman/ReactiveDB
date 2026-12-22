// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declarations and values of list reductions.</summary>
public sealed class CollectionListReductionTests
{
    /// <summary>Checks typed empty and all-null reductions without evaluating source rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNullInputsRetainDeclarations()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE src (numbers INTEGER[], words VARCHAR[], flags BOOLEAN[])", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO src VALUES ([NULL], [NULL], [NULL])", token);
        const string projection = "SELECT list_min(numbers) AS minimum, list_max(words) AS maximum, "
            + "list_first(numbers) AS first_value, list_bool_and(flags) AS all_true, list_product(numbers) AS product, list_string_agg(words) AS joined FROM src";
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_result AS {projection} WHERE false", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE null_result AS {projection}", token);
        string[] expected = ["INTEGER", "VARCHAR", "INTEGER", "BOOLEAN", "DOUBLE", "VARCHAR"];
        foreach (var table in new[] { "empty_result", "null_result" })
        {
            var fields = await db.Current.QuerySql($"SELECT type FROM pragma_table_info('{table}') ORDER BY cid", token).ToArrayAsync();
            await Assert.That(fields.Length).IsEqualTo(expected.Length);
            for (var index = 0; index < expected.Length; index++)
            {
                await Assert.That(fields[index]["type"]).IsEqualTo(expected[index]);
            }
        }

        var empty = await db.Current.QuerySql("SELECT * FROM empty_result", token).ToArrayAsync();
        await Assert.That(empty).IsEmpty();
        var nulls = await db.Current.QuerySql("SELECT * FROM null_result", token).SingleAsync();
        foreach (var value in nulls.Values)
        {
            await Assert.That(value).IsNull();
        }
    }

    /// <summary>Preserves reduction values and dynamic operation dispatch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValuesAndDynamicOperation()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE src (numbers INTEGER[], words VARCHAR[], flags BOOLEAN[], operation VARCHAR)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO src VALUES ([1, NULL, 3], ['b', 'a'], [true, false], 'sum')", token);
        const string sql = "SELECT list_min(numbers) AS minimum, list_max(words) AS maximum, list_bool_and(flags) AS all_true, "
            + "list_product(numbers) AS product, list_string_agg(words) AS joined, list_aggregate(numbers, operation) AS dynamic_value FROM src";
        var row = await db.Current.QuerySql(sql, token).SingleAsync();
        const double product = 3D;
        const decimal sum = 4M;
        await Assert.That(row["minimum"]).IsEqualTo(1);
        await Assert.That(row["maximum"]).IsEqualTo("b");
        await Assert.That(row["all_true"]).IsFalse();
        await Assert.That(row["product"]).IsEqualTo(product);
        await Assert.That(row["joined"]).IsEqualTo("b,a");
        await Assert.That(row["dynamic_value"]).IsEqualTo(sum);
    }
}

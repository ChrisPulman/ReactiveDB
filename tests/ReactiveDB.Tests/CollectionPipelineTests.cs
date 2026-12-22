// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks the documented collection declaration pipeline end to end.</summary>
public sealed class CollectionPipelineTests
{
    /// <summary>Documented collection projection.</summary>
    private const string Projection = "SELECT list_sort(numbers) AS sorted, "
        + "list_grade_up(numbers) AS positions, list_distinct(numbers) AS distinct_values, "
        + "list_resize(numbers, 4) AS resized, list_select(numbers, [2, 1]) AS selected, "
        + "list_zip(numbers, labels) AS paired, map_keys(attributes) AS keys, map_values(attributes) AS vals, "
        + "list_filter(numbers, lambda x: x > 0) AS positive, list_min(numbers) AS minimum FROM source_lists";

    /// <summary>Expected output names in projection order.</summary>
    private static readonly string[] Names = ["sorted", "positions", "distinct_values", "resized", "selected", "paired", "keys", "vals", "positive", "minimum"];

    /// <summary>Expected persisted declarations in projection order.</summary>
    private static readonly string[] Types = ["BIGINT[]", "BIGINT[]", "BIGINT[]", "BIGINT[]", "BIGINT[]", "TUPLE(BIGINT, VARCHAR)[]", "VARCHAR[]", "BIGINT[]", "BIGINT[]", "BIGINT"];

    /// <summary>Preserves every documented declaration for an empty source and null collections.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyAndNullSourceRetainEveryType()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE source_lists (numbers BIGINT[3], labels VARCHAR[], attributes MAP(VARCHAR, BIGINT))", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_results AS {Projection}", CancellationToken.None);
        await AssertSchemaAsync(database, "empty_results");
        var empty = await database.Current.QuerySql("SELECT * FROM empty_results", CancellationToken.None).ToArrayAsync();
        await Assert.That(empty.Length).IsEqualTo(0);

        _ = await database.ExecuteSqlAsync("INSERT INTO source_lists VALUES (NULL, NULL, NULL)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE null_results AS {Projection}", CancellationToken.None);
        await AssertSchemaAsync(database, "null_results");
        var row = await database.Current.QuerySql("SELECT * FROM null_results", CancellationToken.None).SingleAsync();
        foreach (var name in Names)
        {
            if (name != "paired")
            {
                await Assert.That(row[name]).IsNull();
            }
        }

        await Assert.That(((IList)row["paired"]!).Count).IsEqualTo(0);
    }

    /// <summary>Checks all result column names and declarations in ordinal order.</summary>
    /// <param name="database">Database containing the result table.</param>
    /// <param name="table">Result table name.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertSchemaAsync(Database database, string table)
    {
        var rows = await database.Current.QuerySql($"SELECT name, type FROM pragma_table_info('{table}') ORDER BY cid", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Names.Length);
        for (var index = 0; index < Names.Length; index++)
        {
            await Assert.That(rows[index]["name"]).IsEqualTo(Names[index]);
            await Assert.That(rows[index]["type"]).IsEqualTo(Types[index]);
        }
    }
}

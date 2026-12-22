// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared tuple list types for list zip.</summary>
public sealed class CollectionZipTests
{
    /// <summary>Declaration of the zipped mixed source lists.</summary>
    private const string TupleListType = "TUPLE(BIGINT, VARCHAR, VARCHAR[], BOOLEAN)[]";

    /// <summary>Creates an empty CTAS and an all-null result with declarations from source columns.</summary>
    /// <param name="function">List zip alias.</param>
    /// <param name="flag">Explicit truncation flag expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("list_zip", "true")]
    [Arguments("array_zip", "false")]
    [Arguments("list_zip", "CAST(NULL AS BOOLEAN)")]
    public async Task EmptyAndNullElementsPreserveTypes(string function, string flag)
    {
        var database = await CreateSourceAsync();
        var expression = $"{function}(numbers, labels, nested, flags, {flag})";
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_zip AS SELECT {expression} AS v FROM source WHERE false", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE null_zip AS SELECT {expression} AS v FROM source WHERE id = 1", CancellationToken.None);
        await Assert.That(await TypeAsync(database, "empty_zip")).IsEqualTo(TupleListType);
        await Assert.That(await TypeAsync(database, "null_zip")).IsEqualTo(TupleListType);
        var rows = await database.Current.QuerySql("SELECT v FROM empty_zip", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        var row = await database.Current.QuerySql("SELECT len(v) AS n, v[1][1] AS a, v[1][2] AS b, v[1][3] AS c, v[1][4] AS d FROM null_zip", CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(1L);
        await Assert.That(row["a"]).IsNull();
        await Assert.That(row["b"]).IsNull();
        await Assert.That(row["c"]).IsNull();
        await Assert.That(row["d"]).IsNull();
    }

    /// <summary>Preserves nested elements and truncates values without changing the tuple declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedValuesAndTruncation()
    {
        var database = await CreateSourceAsync();
        _ = await database.ExecuteSqlAsync("CREATE TABLE zipped AS SELECT list_zip(numbers, labels, nested, flags, CAST(true AS BOOLEAN)) AS v FROM source WHERE id = 2", CancellationToken.None);
        await Assert.That(await TypeAsync(database, "zipped")).IsEqualTo(TupleListType);
        var row = await database.Current.QuerySql("SELECT len(v) AS n, v[1][1] AS a, v[1][2] AS b, v[1][3][1] AS c, v[1][4] AS d FROM zipped", CancellationToken.None).SingleAsync();
        const long number = 7;
        await Assert.That(row["n"]).IsEqualTo(1L);
        await Assert.That(row["a"]).IsEqualTo(number);
        await Assert.That(row["b"]).IsEqualTo("first");
        await Assert.That(row["c"]).IsEqualTo("nested");
        await Assert.That((bool)row["d"]!).IsTrue();
    }

    /// <summary>Preserves runtime behavior when a dynamic trailing Boolean is not a statically known flag.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DynamicFlagKeepsRuntimeBehavior()
    {
        var database = await CreateSourceAsync();
        const string sql = "SELECT id, len(list_zip(numbers, labels, flag)) AS n, list_zip(numbers, labels, flag)[1] AS pair FROM source ORDER BY id";
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        const int nullFlagArity = 3;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["n"]).IsEqualTo(1L);
        await Assert.That(((IReadOnlyList<object?>)rows[0]["pair"]!).Count).IsEqualTo(nullFlagArity);
        await Assert.That(rows[1]["n"]).IsEqualTo(1L);
        await Assert.That(((IReadOnlyList<object?>)rows[1]["pair"]!).Count).IsEqualTo(count);
    }

    /// <summary>Creates typed input lists with null and mixed elements.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateSourceAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE source (id INTEGER, numbers BIGINT[], labels VARCHAR[], nested VARCHAR[][], flags BOOLEAN[], flag BOOLEAN)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO source VALUES (1, [NULL], [NULL], [NULL], [NULL], NULL), "
            + "(2, [7, 8], ['first'], [['nested']], [true], true)",
            CancellationToken.None);
        return database;
    }

    /// <summary>Reads the persisted type of the output column.</summary>
    /// <param name="database">Database containing the table.</param>
    /// <param name="table">Table name.</param>
    /// <returns>Column declaration.</returns>
    private static async Task<object?> TypeAsync(Database database, string table)
    {
        var row = await database.Current.QuerySql($"SELECT type FROM pragma_table_info('{table}') WHERE cid = 0", CancellationToken.None).SingleAsync();
        return row["type"];
    }
}

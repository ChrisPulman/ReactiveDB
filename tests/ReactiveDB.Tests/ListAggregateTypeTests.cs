// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list aggregate result types when no non-null element establishes them.</summary>
public sealed class ListAggregateTypeTests
{
    /// <summary>Declaration derived from a decimal source column.</summary>
    private const string DecimalList = "DECIMAL(10,2)[]";

    /// <summary>Label of the first projected element.</summary>
    private const string First = "first";

    /// <summary>Derives element types from arguments for empty, all-null and nested results.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EmptyAndAllNull()
    {
        var database = await SourceAsync(new());
        await database.ExecuteSqlAsync("CREATE TABLE empty_list AS SELECT list(s) AS v FROM src WHERE false", CancellationToken.None);
        await database.ExecuteSqlAsync("CREATE TABLE null_list AS SELECT array_agg(DISTINCT s ORDER BY s) AS v FROM src", CancellationToken.None);
        await database.ExecuteSqlAsync("CREATE TABLE grouped AS SELECT s, list(n) FILTER (WHERE n > 0) AS v FROM src WHERE false GROUP BY s", CancellationToken.None);
        await database.ExecuteSqlAsync("CREATE TABLE nested AS SELECT struct_pack(a := list(l)) AS v FROM src WHERE false", CancellationToken.None);
        await database.ExecuteSqlAsync("CREATE TABLE derived AS SELECT v FROM (SELECT list(d) AS v FROM src WHERE false) q", CancellationToken.None);
        await database.ExecuteSqlAsync("CREATE TABLE untyped AS SELECT list(NULL) AS v FROM src", CancellationToken.None);

        await Assert.That(await TypeAsync(database.Current, "empty_list")).IsEqualTo("VARCHAR[]");
        await Assert.That(await TypeAsync(database.Current, "null_list")).IsEqualTo("VARCHAR[]");
        await Assert.That(await TypeAsync(database.Current, "grouped", 1)).IsEqualTo("BIGINT[]");
        await Assert.That(await TypeAsync(database.Current, "nested")).IsEqualTo("STRUCT(a VARCHAR[][])");
        await Assert.That(await TypeAsync(database.Current, "derived")).IsEqualTo(DecimalList);
        await Assert.That(await TypeAsync(database.Current, "untyped")).IsEqualTo("INTEGER[]");

        var groups = await database.Current.QuerySql("SELECT v FROM grouped", CancellationToken.None).ToListAsync();
        await Assert.That(groups).IsEmpty();
        var empty = await database.Current.QuerySql("SELECT v FROM empty_list", CancellationToken.None).SingleAsync();
        await Assert.That(empty["v"]).IsNull();
        var nulls = await database.Current.QuerySql("SELECT len(v) AS n, v[1] AS first FROM null_list", CancellationToken.None).SingleAsync();
        await Assert.That(nulls["n"]).IsEqualTo(1L);
        await Assert.That(nulls[First]).IsNull();
    }

    /// <summary>Keeps the inferred list type through journal replay and checkpoint recovery.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Reopen()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "lists.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE src(s VARCHAR, n BIGINT, d DECIMAL(10,2), l VARCHAR[])", CancellationToken.None);
                _ = await file.ExecuteSqlAsync("CREATE TABLE totals AS SELECT list(d) AS v FROM src", CancellationToken.None);
                _ = await file.ExecuteSqlAsync("INSERT INTO totals VALUES ([1.25, NULL])", CancellationToken.None);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(await TypeAsync(replayed.Current, "totals")).IsEqualTo(DecimalList);
                await replayed.CheckpointAsync(CancellationToken.None);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(await TypeAsync(recovered.Current, "totals")).IsEqualTo(DecimalList);
            var row = await recovered.Current.QuerySql("SELECT v[1] AS first, v[2] AS second FROM totals WHERE v IS NOT NULL", CancellationToken.None).SingleAsync();
            const decimal expected = 1.25M;
            await Assert.That(row[First]).IsEqualTo(expected);
            await Assert.That(row["second"]).IsNull();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Rejects values that do not convert to the inferred element type.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsIncompatibleElements()
    {
        var database = await SourceAsync(new());
        await database.ExecuteSqlAsync("CREATE TABLE counts AS SELECT list(n) AS v FROM src WHERE false", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO counts VALUES ([7])", CancellationToken.None);
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO counts VALUES (['x'])", CancellationToken.None)).Throws<FormatException>();
        var row = await database.Current.QuerySql("SELECT v[1] AS first FROM counts WHERE v IS NOT NULL", CancellationToken.None).SingleAsync();
        const long expected = 7;
        await Assert.That(row[First]).IsEqualTo(expected);
    }

    /// <summary>Creates a source table with one all-null row.</summary>
    /// <param name="database">Target database.</param>
    /// <returns>The populated database.</returns>
    private static async Task<Database> SourceAsync(Database database)
    {
        await database.ExecuteSqlAsync("CREATE TABLE src(s VARCHAR, n BIGINT, d DECIMAL(10,2), l VARCHAR[])", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO src VALUES (NULL, NULL, NULL, NULL)", CancellationToken.None);
        return database;
    }

    /// <summary>Reads a persisted column declaration.</summary>
    /// <param name="snapshot">Catalog snapshot to inspect.</param>
    /// <param name="table">Table name.</param>
    /// <param name="column">Zero-based column ordinal.</param>
    /// <returns>Declared type.</returns>
    private static async Task<object?> TypeAsync(DatabaseSnapshot snapshot, string table, int column = 0)
    {
        var row = await snapshot.QuerySql($"SELECT type FROM pragma_table_info('{table}') WHERE cid = {column}", CancellationToken.None).SingleAsync();
        return row["type"];
    }
}

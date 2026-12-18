// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks type-preserving aggregate result types when no non-null value establishes them.</summary>
public sealed class ValueAggregateTypeTests
{
    /// <summary>Decimal declaration retained from the source column.</summary>
    private const string Amount = "DECIMAL(10,2)";

    /// <summary>Table holding reductions of an empty source.</summary>
    private const string Reduced = "reduced";

    /// <summary>Retains the argument declaration for empty and all-null inputs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EmptyAndAllNull()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE source (value VARCHAR)", CancellationToken.None);
        await database.ExecuteSqlAsync(
            "CREATE TABLE reduced AS SELECT MIN(value) AS lo, MAX(value) AS hi, FIRST(value) AS earliest, LAST(value) AS latest, ANY_VALUE(value) AS arbitrary FROM source",
            CancellationToken.None);
        await Assert.That(await TypesAsync(database.Current, Reduced)).IsEqualTo("VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR");

        var row = await database.Current.QuerySql("SELECT lo, hi, earliest, latest, arbitrary FROM reduced", CancellationToken.None).SingleAsync();
        await Assert.That(row["lo"]).IsNull();
        await Assert.That(row["arbitrary"]).IsNull();

        await database.ExecuteSqlAsync("CREATE TABLE typed (n BIGINT, d DECIMAL(10,2), day DATE)", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO typed VALUES (NULL, NULL, NULL), (NULL, NULL, NULL)", CancellationToken.None);
        await database.ExecuteSqlAsync(
            "CREATE TABLE nulls AS SELECT min(d) AS lo, max(DISTINCT day) AS hi, first(d ORDER BY n DESC) AS earliest, "
            + "last(day) FILTER (WHERE n > 0) AS latest, arbitrary(d) AS alias, struct_pack(a := max(day)) AS nested, count(d) AS counted FROM typed",
            CancellationToken.None);
        await Assert.That(await TypesAsync(database.Current, "nulls"))
            .IsEqualTo("DECIMAL(10,2), DATE, DECIMAL(10,2), DATE, DECIMAL(10,2), STRUCT(a DATE), BIGINT");

        await database.ExecuteSqlAsync("CREATE TABLE grouped AS SELECT n, min(day) AS lo FROM typed WHERE false GROUP BY n", CancellationToken.None);
        await Assert.That(await TypesAsync(database.Current, "grouped")).IsEqualTo("BIGINT, DATE");
        await Assert.That(await database.Current.QuerySql("SELECT lo FROM grouped", CancellationToken.None).ToListAsync()).IsEmpty();
    }

    /// <summary>Keeps null and ordering semantics while recording the source type.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Values()
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE source (n INTEGER, value VARCHAR)", CancellationToken.None);
        await database.ExecuteSqlAsync("INSERT INTO source VALUES (1, NULL), (2, 'b'), (3, 'a'), (4, NULL)", CancellationToken.None);
        await database.ExecuteSqlAsync(
            "CREATE TABLE reduced AS SELECT MIN(value) AS lo, MAX(value) AS hi, FIRST(value ORDER BY n) AS earliest, "
            + "LAST(value ORDER BY n) AS latest, ANY_VALUE(value ORDER BY n) AS arbitrary FROM source",
            CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT lo, hi, earliest, latest, arbitrary FROM reduced", CancellationToken.None).SingleAsync();
        await Assert.That(row["lo"]).IsEqualTo("a");
        await Assert.That(row["hi"]).IsEqualTo("b");
        await Assert.That(row["earliest"]).IsNull();
        await Assert.That(row["latest"]).IsNull();
        await Assert.That(row["arbitrary"]).IsEqualTo("b");
        await Assert.That(await TypesAsync(database.Current, Reduced)).IsEqualTo("VARCHAR, VARCHAR, VARCHAR, VARCHAR, VARCHAR");
    }

    /// <summary>Recovers the declaration and enforces it for later writes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReopenAndReject()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "values.dbrx");
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE source (d DECIMAL(10,2))", CancellationToken.None);
                _ = await file.ExecuteSqlAsync("CREATE TABLE reduced AS SELECT max(d) AS hi FROM source", CancellationToken.None);
                _ = await file.ExecuteSqlAsync("INSERT INTO reduced VALUES (1.25)", CancellationToken.None);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(await TypesAsync(replayed.Current, Reduced)).IsEqualTo(Amount);
                await replayed.CheckpointAsync(CancellationToken.None);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(await TypesAsync(recovered.Current, Reduced)).IsEqualTo(Amount);
            await Assert.That(async () => await recovered.ExecuteSqlAsync("INSERT INTO reduced VALUES ('x')", CancellationToken.None)).Throws<FormatException>();
            var row = await recovered.Current.QuerySql("SELECT hi FROM reduced WHERE hi IS NOT NULL", CancellationToken.None).SingleAsync();
            const decimal expected = 1.25M;
            await Assert.That(row["hi"]).IsEqualTo(expected);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Keeps MODE argument types and text aggregate VARCHAR results through recovery without changing ties or ordering.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ModeAndText()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "text.dbrx");
        const string expected = "DECIMAL(10,2), VARCHAR, VARCHAR, VARCHAR, VARCHAR";
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE source (s VARCHAR, n BIGINT, d DECIMAL(10,2))", CancellationToken.None);
                _ = await file.ExecuteSqlAsync(
                    "CREATE TABLE reduced AS SELECT mode(d) AS common, mode() WITHIN GROUP (ORDER BY s DESC) AS ordered, string_agg(n, ';') AS joined, "
                    + "group_concat(s ORDER BY s) AS sorted, listagg(s || 'x', '-') AS computed FROM source",
                    CancellationToken.None);
                _ = await file.ExecuteSqlAsync("INSERT INTO reduced VALUES (1.25, 'a', '1', 'a', 'ax')", CancellationToken.None);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(await TypesAsync(replayed.Current, Reduced)).IsEqualTo(expected);
                await replayed.CheckpointAsync(CancellationToken.None);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(await TypesAsync(recovered.Current, Reduced)).IsEqualTo(expected);
            await Assert.That(async () => await recovered.ExecuteSqlAsync("INSERT INTO reduced (common) VALUES ('x')", CancellationToken.None)).Throws<FormatException>();

            _ = await recovered.ExecuteSqlAsync("INSERT INTO source VALUES ('y', 2, 2.50), ('x', 1, 2.50), ('x', NULL, 1.00), ('y', 3, 1.00)", CancellationToken.None);
            var row = await recovered.Current.QuerySql(
                "SELECT mode(d) AS common, mode() WITHIN GROUP (ORDER BY s DESC) AS ordered, string_agg(n, ';') AS joined, group_concat(s ORDER BY s) AS sorted FROM source",
                CancellationToken.None).SingleAsync();
            const decimal first = 2.50M;
            await Assert.That(row["common"]).IsEqualTo(first);
            await Assert.That(row["ordered"]).IsEqualTo("y");
            await Assert.That(row["joined"]).IsEqualTo("2;1;3");
            await Assert.That(row["sorted"]).IsEqualTo("x,x,y,y");
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Declares Boolean reductions through recovery and nesting without changing three-valued results.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Boolean()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "flags.dbrx");
        const string expected = "BOOLEAN, BOOLEAN, STRUCT(a BOOLEAN), BOOLEAN[]";
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE source (flag BOOLEAN, n INTEGER)", CancellationToken.None);
                _ = await file.ExecuteSqlAsync("INSERT INTO source VALUES (NULL, NULL)", CancellationToken.None);
                _ = await file.ExecuteSqlAsync(
                    "CREATE TABLE reduced AS SELECT bool_and(flag) AS every, bool_or(n > 0) FILTER (WHERE n IS NOT NULL) AS some, "
                    + "struct_pack(a := bool_and(flag)) AS nested, [bool_or(flag)] AS listed FROM source",
                    CancellationToken.None);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(await TypesAsync(replayed.Current, Reduced)).IsEqualTo(expected);
                await replayed.CheckpointAsync(CancellationToken.None);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(await TypesAsync(recovered.Current, Reduced)).IsEqualTo(expected);
            var empty = await recovered.Current.QuerySql("SELECT every, some FROM reduced", CancellationToken.None).SingleAsync();
            await Assert.That(empty["every"]).IsNull();
            await Assert.That(empty["some"]).IsNull();
            await Assert.That(async () => await recovered.ExecuteSqlAsync("INSERT INTO reduced (every) VALUES ('x')", CancellationToken.None)).Throws<FormatException>();

            _ = await recovered.ExecuteSqlAsync("INSERT INTO source VALUES (true, 1), (false, -1), (NULL, 2)", CancellationToken.None);
            var row = await recovered.Current.QuerySql("SELECT bool_and(flag) AS every, bool_or(flag) AS some, bool_or(n < -5) AS none FROM source", CancellationToken.None).SingleAsync();
            await Assert.That((bool?)row["every"]).IsFalse();
            await Assert.That((bool?)row["some"]).IsTrue();
            await Assert.That((bool?)row["none"]).IsFalse();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Reads persisted column declarations in ordinal order.</summary>
    /// <param name="snapshot">Catalog snapshot to inspect.</param>
    /// <param name="table">Table name.</param>
    /// <returns>Comma-separated declared types.</returns>
    private static async Task<string> TypesAsync(DatabaseSnapshot snapshot, string table)
    {
        var row = await snapshot.QuerySql($"SELECT string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('{table}')", CancellationToken.None).SingleAsync();
        return (string)row["types"]!;
    }
}

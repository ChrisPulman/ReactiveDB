// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks CTAS map promotion through journal and checkpoint recovery.</summary>
public sealed class StructuralMapRecoveryTests
{
    /// <summary>Promoted scalar map declaration.</summary>
    private const string MapType = "MAP(BIGINT, DOUBLE)";

    /// <summary>Promoted nested map declaration.</summary>
    private const string NestedMapType = "MAP(BIGINT, MAP(BIGINT, DOUBLE))";

    /// <summary>Second promoted key.</summary>
    private const long SecondKey = 2L;

    /// <summary>Inner promoted key.</summary>
    private const long InnerKey = 3L;

    /// <summary>First source value after promotion.</summary>
    private const double FirstValue = 5D;

    /// <summary>Second source value.</summary>
    private const double SecondValue = 2.5D;

    /// <summary>Preserves promoted schema, map keys and lookups after replay and checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PromotedMapsSurviveRecovery()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "promoted.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE narrow (m MAP(INTEGER, INTEGER))", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE wide (m MAP(BIGINT, DOUBLE))", token);
                _ = await file.ExecuteSqlAsync("INSERT INTO narrow VALUES (MAP([1], [5])), (NULL)", token);
                _ = await file.ExecuteSqlAsync("INSERT INTO wide VALUES (MAP([2], [2.5]))", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE combined AS SELECT m FROM narrow UNION ALL SELECT m FROM wide", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE empty_maps AS SELECT m FROM narrow WHERE false UNION ALL SELECT m FROM wide WHERE false", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE inner_narrow (m MAP(INTEGER, MAP(INTEGER, INTEGER)))", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE inner_wide (m MAP(BIGINT, MAP(BIGINT, DOUBLE)))", token);
                _ = await file.ExecuteSqlAsync("INSERT INTO inner_narrow VALUES (MAP([1], [MAP([3], [5])]))", token);
                _ = await file.ExecuteSqlAsync("INSERT INTO inner_wide VALUES (MAP([1], [MAP([3], [2.5])]))", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE nested_maps AS SELECT m FROM inner_narrow UNION ALL SELECT m FROM inner_wide", token);
                await CheckAsync(file.Current);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(replayed.Current);
                await replayed.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckAsync(restored.Current);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks promoted declarations and key conversions in a captured snapshot.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseSnapshot snapshot)
    {
        var token = CancellationToken.None;
        await CheckTypeAsync(snapshot, "combined", MapType);
        await CheckTypeAsync(snapshot, "empty_maps", MapType);
        await CheckTypeAsync(snapshot, "nested_maps", NestedMapType);
        await Assert.That(await snapshot.QuerySql("SELECT m FROM empty_maps", token).CountAsync()).IsEqualTo(0);
        var nulls = await snapshot.QuerySql("SELECT m FROM combined WHERE m IS NULL", token).ToArrayAsync();
        await Assert.That(nulls.Length).IsEqualTo(1);
        const string scalar = "SELECT map_keys(m)[1] AS k, map_extract_value(m,1) AS one, map_extract_value(m,2) AS two FROM combined WHERE m IS NOT NULL ORDER BY k";
        var rows = await snapshot.QuerySql(scalar, token).ToArrayAsync();
        const int rowCount = 2;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0]["k"]).IsEqualTo(1L);
        await Assert.That(rows[0]["one"]).IsEqualTo(FirstValue);
        await Assert.That(rows[0]["two"]).IsNull();
        await Assert.That(rows[1]["k"]).IsEqualTo(SecondKey);
        await Assert.That(rows[1]["one"]).IsNull();
        await Assert.That(rows[1]["two"]).IsEqualTo(SecondValue);

        const string nested = "SELECT map_keys(m)[1] AS outer_key, map_keys(map_extract_value(m,1))[1] AS inner_key, "
            + "map_extract_value(map_extract_value(m,1),3) AS result FROM nested_maps ORDER BY result";
        var results = await snapshot.QuerySql(nested, token).ToArrayAsync();
        await Assert.That(results.Length).IsEqualTo(rowCount);
        foreach (var row in results)
        {
            await Assert.That(row["outer_key"]).IsEqualTo(1L);
            await Assert.That(row["inner_key"]).IsEqualTo(InnerKey);
        }

        await Assert.That(results[0]["result"]).IsEqualTo(SecondValue);
        await Assert.That(results[1]["result"]).IsEqualTo(FirstValue);
    }

    /// <summary>Reads the declared CTAS map type from the catalog.</summary>
    /// <param name="snapshot">Database snapshot.</param>
    /// <param name="table">Table to inspect.</param>
    /// <param name="expected">Expected declaration.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckTypeAsync(DatabaseSnapshot snapshot, string table, string expected)
    {
        var row = await snapshot.QuerySql($"DESCRIBE {table}", CancellationToken.None).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo(expected);
    }
}

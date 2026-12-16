// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the signed 128-bit SQL type produced by factorial.</summary>
public sealed class FactorialStorageTests
{
    /// <summary>Exercises wide and narrow conversions without lossy floating intermediates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Conversions()
    {
        const long factorial = 120;
        const string sql = "SELECT CAST(5! AS BIGINT), TRY_CAST(33! AS BIGINT), TRY_CAST('-170141183460469231731687303715884105728'::HUGEINT AS BIGINT), "
            + "CAST(1 AS INT128), '170141183460469231731687303715884105727'::HUGEINT, "
            + "TRY_CAST(1e100 AS HUGEINT), TRY_CAST(-1e100 AS HUGEINT)";
        await GroupingAssertions.CheckAsync(sql, [[factorial, null, null, (Int128)1, Int128.MaxValue, null, null]]);
    }

    /// <summary>Persists the largest factorial through inferred schema, replay and checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Recovery()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "factorial.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await db.ExecuteSqlAsync("CREATE TABLE products AS SELECT 33! AS result", token);
            }

            await using (var replay = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(replay);
                await replay.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckAsync(restored);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks the full 37-digit value.</summary>
    /// <param name="db">Reopened store.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseFile db)
    {
        var token = CancellationToken.None;
        var row = await db.Current.QuerySql("SELECT result FROM products", token).SingleAsync(token);
        var expected = Int128.Parse("8683317618811886495518194401280000000", System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(row["result"]).IsEqualTo(expected);
    }
}

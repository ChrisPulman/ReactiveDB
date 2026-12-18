// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks descriptor round trips through journal and checkpoint decoding.</summary>
public sealed class TypeRecoveryTests
{
    /// <summary>Restores canonical type names, child metadata and SQL nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTrip()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "types.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                const string sql = "CREATE TABLE shapes AS SELECT make_type('map',make_type('int'),make_type('list',make_type('decimal',10,2))) AS shape";
                _ = await db.ExecuteSqlAsync(sql, token);
                _ = await db.ExecuteSqlAsync("INSERT INTO shapes VALUES (NULL)", token);
            }

            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(db);
                await db.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckAsync(restored);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Only valid declaration strings can be converted to TYPE.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validate()
    {
        var db = new Database();
        const string query = "SELECT CAST('int' AS TYPE) AS descriptor, TRY_CAST('MAP(INT)' AS TYPE) AS bad, TRY_CAST(1 AS TYPE) AS number";
        var row = await db.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["descriptor"]).IsEqualTo(SqlLogicalType.Parse("INTEGER"));
        await Assert.That(row["bad"]).IsNull();
        await Assert.That(row["number"]).IsNull();
        await Assert.That(async () => await db.Current.QuerySql("SELECT CAST('MAP(INT)' AS TYPE)", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Checks the decoded descriptor and null row.</summary>
    /// <param name="database">Reopened database.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseFile database)
    {
        const string query = "SELECT shape FROM shapes WHERE shape IS NOT NULL";
        var row = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["shape"]).IsEqualTo(SqlLogicalType.Parse("MAP(INTEGER, DECIMAL(10,2)[])"));
        var missing = await database.Current.QuerySql("SELECT shape FROM shapes WHERE shape IS NULL", CancellationToken.None).SingleAsync();
        await Assert.That(missing["shape"]).IsNull();
    }
}

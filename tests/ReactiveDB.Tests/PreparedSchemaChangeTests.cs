// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that prepared statements bind names again after a schema change (HOST-02).</summary>
public sealed class PreparedSchemaChangeTests
{
    /// <summary>Executes the prepared query.</summary>
    private const string Execute = "EXECUTE wanted(1)";

    /// <summary>Column that the schema changes replace or remove.</summary>
    private const string Column = "v";

    /// <summary>A replaced column is read by name, although another column has its former position.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReplacedColumnIsReadByName()
    {
        const int before = 10;
        const int after = 99;
        var token = CancellationToken.None;
        var database = await PrepareAsync();
        var template = SqlParameters.Prepare("SELECT v FROM t WHERE id = $1");
        await Assert.That((await database.Current.QuerySql(Execute, token).SingleAsync(token))[Column]).IsEqualTo(before);
        await SqlCatalogTestHelpers.SetupAsync(database, "ALTER TABLE t RENAME COLUMN v TO decoy; ALTER TABLE t ADD COLUMN v INTEGER DEFAULT 99");
        await Assert.That((await database.Current.QuerySql(Execute, token).SingleAsync(token))[Column]).IsEqualTo(after);
        await Assert.That((await template.Bind(1).Query(database.Current, token).SingleAsync(token))[Column]).IsEqualTo(after);
    }

    /// <summary>A removed column is a schema error, not the value of a neighbour.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RemovedColumnIsAnError()
    {
        var token = CancellationToken.None;
        var database = await PrepareAsync();
        await SqlCatalogTestHelpers.SetupAsync(database, "ALTER TABLE t ADD COLUMN w INTEGER DEFAULT 99; ALTER TABLE t DROP COLUMN v");
        var error = await Assert.That(async () => await database.Current.QuerySql(Execute, token).SingleAsync(token)).Throws<ArgumentException>();
        await Assert.That(error!.Message).StartsWith("Unknown mapped column 'v'.");
    }

    /// <summary>Creates a table and a prepared query.</summary>
    /// <returns>Database.</returns>
    private static async Task<Database> PrepareAsync()
    {
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TABLE t (id INTEGER PRIMARY KEY, v INTEGER); INSERT INTO t VALUES (1, 10)");
        _ = await database.ExecuteSqlAsync("PREPARE wanted (INTEGER) AS SELECT v FROM t WHERE id = $1", CancellationToken.None);
        return database;
    }
}

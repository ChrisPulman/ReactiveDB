// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies that loaded functions do not change how other statements read their tables.</summary>
public sealed class ExtensionIndexTests
{
    /// <summary>Statement that activates the built-in spatial functions.</summary>
    private const string LoadSpatial = "LOAD spatial";

    /// <summary>Plan entry that names the access path.</summary>
    private const string Scan = "scan";

    /// <summary>Statements read through an index after functions were loaded, unless they call one.</summary>
    /// <param name="load">Statement that activates functions.</param>
    /// <param name="condition">Condition of the query.</param>
    /// <param name="expected">Access path.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(LoadSpatial, "id = 2", "primary index")]
    [Arguments(LoadSpatial, "name = 'two'", "lookup index")]
    [Arguments(LoadSpatial, "id = 2 AND st_x(ST_Point(1, 2)) = 1", "sequential")]
    [Arguments("LOAD app", "id = 2", "primary index")]
    [Arguments("LOAD app", "id = 2 AND APP_same(id) = 2", "sequential")]
    public async Task LoadedFunctionsKeepIndexes(string load, string condition, string expected)
    {
        const int second = 2;
        var database = new Database([new ApplicationScalarExtension("app", "1.0.0", [ApplicationScalarFunction.Create<int, int>("app_same", static value => value)])]);
        foreach (var statement in (string[])["CREATE TABLE t (id INTEGER PRIMARY KEY, name VARCHAR)", "CREATE INDEX names ON t (name)", "INSERT INTO t VALUES (1, 'one'), (2, 'two')", load])
        {
            _ = await database.ExecuteSqlAsync(statement, CancellationToken.None);
        }

        var query = $"SELECT id FROM t WHERE {condition}";
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", CancellationToken.None).ToArrayAsync();
        var access = Array.Find(plan, static row => (string)row["explain_key"]! == Scan)!["explain_value"];
        await Assert.That(access).IsEqualTo(expected);
        var row = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(second);
    }

    /// <summary>A view keeps its spatial functions when the query that reads it calls none.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ViewsKeepFunctions()
    {
        const int stored = 3;
        var database = new Database();
        foreach (var statement in (string[])[LoadSpatial, "CREATE TABLE t (id INTEGER)", $"INSERT INTO t VALUES ({stored})", "CREATE VIEW v AS SELECT id, ST_X(ST_Point(id,1)) AS x FROM t"])
        {
            _ = await database.ExecuteSqlAsync(statement, CancellationToken.None);
        }

        var row = await database.Current.QuerySql("SELECT x FROM v", CancellationToken.None).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo((double)stored);
    }
}

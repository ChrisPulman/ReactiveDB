// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests the database list through public SQL snapshot queries.</summary>
public sealed class SqlPragmaDatabaseListTests
{
    /// <summary>Field count.</summary>
    private const int FieldCount = 3;

    /// <summary>Returns the primary in-memory database for both PRAGMA forms.</summary>
    /// <param name="sql">Database list statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("PRAGMA database_list")]
    [Arguments("PRAGMA database_list()")]
    public async Task PragmaReturnsPrimaryDatabase(string sql)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(FieldCount);
        await Assert.That(rows[0]["seq"]).IsTypeOf<int>();
        await Assert.That(rows[0]["seq"]).IsEqualTo(0);
        await Assert.That(rows[0]["name"]).IsEqualTo("reactivedb");
        await Assert.That(rows[0]["file"]).IsNull();
    }

    /// <summary>Supports selecting, aliasing and filtering the table function.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TableFunctionSupportsProjectionAndFilters()
    {
        var snapshot = new Database().Current;
        const string sql = "SELECT d.name AS database_name, d.seq AS ordinal, d.file AS path FROM pragma_database_list() AS d WHERE d.name = 'reactivedb' AND d.seq = 0";
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Count).IsEqualTo(FieldCount);
        await Assert.That(rows[0]["database_name"]).IsEqualTo("reactivedb");
        await Assert.That(rows[0]["ordinal"]).IsTypeOf<int>();
        await Assert.That(rows[0]["ordinal"]).IsEqualTo(0);
        await Assert.That(rows[0]["path"]).IsNull();

        var filtered = await snapshot.QuerySql("SELECT * FROM pragma_database_list() WHERE name = 'missing'", CancellationToken.None).ToArrayAsync();
        await Assert.That(filtered.Length).IsEqualTo(0);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks database-list discovery through connection-local catalog bindings.</summary>
public sealed class SqlConnectionDatabaseListTests
{
    /// <summary>First alias.</summary>
    private const string FirstAlias = "Alpha";

    /// <summary>Selected alias.</summary>
    private const string SelectedAlias = "alpha";

    /// <summary>Field count.</summary>
    private const int FieldCount = 3;

    /// <summary>Both forms report the primary catalog and attached aliases in ordinal order, regardless of selection.</summary>
    /// <param name="sql">Database-list query.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("PRAGMA database_list")]
    [Arguments("SELECT * FROM pragma_database_list()")]
    public async Task ListsPrimaryAndAttachments(string sql)
    {
        await using var connection = new DatabaseConnection(new Database());
        await VerifyAsync(connection.QuerySql(sql, default), [SqlInformation.Catalog]);

        await connection.AttachAsync("zeta", new Database(), false, default);
        await connection.AttachAsync(FirstAlias, new Database(), false, default);
        await connection.AttachAsync("beta", new Database(), false, default);
        await VerifyAsync(connection.QuerySql(sql, default), [SqlInformation.Catalog, FirstAlias, "beta", "zeta"]);

        _ = await connection.ExecuteSqlAsync("USE beta", default);
        await VerifyAsync(connection.QuerySql(sql, default), [SqlInformation.Catalog, FirstAlias, "beta", "zeta"]);
    }

    /// <summary>Captured streams retain their binding set and can be scanned repeatedly after detach.</summary>
    /// <param name="sql">Database-list query.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("PRAGMA database_list")]
    [Arguments("SELECT * FROM pragma_database_list()")]
    public async Task CapturedStreamSurvivesDetachAndRepeatedScans(string sql)
    {
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync("zeta", new Database(), false, default);
        await connection.AttachAsync(SelectedAlias, new Database(), false, default);
        _ = await connection.ExecuteSqlAsync("USE alpha", default);

        var captured = connection.QuerySql(sql, default);
        await connection.DetachAsync("zeta", default);

        await VerifyAsync(captured, [SqlInformation.Catalog, SelectedAlias, "zeta"]);
        await VerifyAsync(captured, [SqlInformation.Catalog, SelectedAlias, "zeta"]);
        await VerifyAsync(connection.QuerySql(sql, default), [SqlInformation.Catalog, SelectedAlias]);
    }

    /// <summary>Checks ordered database rows.</summary>
    /// <param name="query">Listing to enumerate.</param>
    /// <param name="expectedNames">Expected database names.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> query, string[] expectedNames)
    {
        var rows = await query.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedNames.Length);
        for (var i = 0; i < expectedNames.Length; i++)
        {
            await Assert.That(rows[i].Count).IsEqualTo(FieldCount);
            await Assert.That(rows[i]["seq"]).IsTypeOf<int>();
            await Assert.That(rows[i]["seq"]).IsEqualTo(i);
            await Assert.That(rows[i]["name"]).IsEqualTo(expectedNames[i]);
            await Assert.That(rows[i]["file"]).IsNull();
        }
    }
}

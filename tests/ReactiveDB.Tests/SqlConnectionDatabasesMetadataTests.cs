// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks connection-scoped native database metadata.</summary>
public sealed class SqlConnectionDatabasesMetadataTests
{
    /// <summary>First alias.</summary>
    private const string FirstAlias = "alpha";

    /// <summary>Identity column.</summary>
    private const string IdentityColumn = "database_oid";

    /// <summary>Lists the primary catalog followed by ordinally sorted aliases with their own access flags.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsAliasesWithSequentialOidsAndReadOnlyFlags()
    {
        await using var connection = new DatabaseConnection(new Database());
        var shared = new Database();
        await connection.AttachAsync("zulu", shared, false, CancellationToken.None);
        await connection.AttachAsync("Beta", new Database(), false, CancellationToken.None);
        await connection.AttachAsync(FirstAlias, shared, true, CancellationToken.None);

        var rows = await connection.QuerySql("SELECT * FROM reactivedb_databases()", CancellationToken.None).ToArrayAsync();

        string[] names = ["reactivedb", "Beta", FirstAlias, "zulu"];
        bool[] readOnly = [false, false, true, false];
        await Assert.That(rows.Length).IsEqualTo(names.Length);
        for (var index = 0; index < names.Length; index++)
        {
            await Assert.That(rows[index]["database_name"]).IsEqualTo(names[index]);
            await Assert.That(rows[index][IdentityColumn]).IsEqualTo(index);
            await Assert.That(rows[index][IdentityColumn]!.GetType()).IsEqualTo(typeof(int));
            await Assert.That(rows[index]["readonly"]).IsEqualTo(readOnly[index]);
        }
    }

    /// <summary>Joins the connection's database listing to native metadata by its sequential identifier.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabaseListJoinsNativeMetadataByOid()
    {
        await using var connection = new DatabaseConnection(new Database());
        var shared = new Database();
        await connection.AttachAsync("zulu", shared, false, CancellationToken.None);
        await connection.AttachAsync("Beta", new Database(), false, CancellationToken.None);
        await connection.AttachAsync(FirstAlias, shared, true, CancellationToken.None);

        var rows = await connection.QuerySql(
            "SELECT p.seq, p.name, d.database_name, d.database_oid FROM pragma_database_list() p JOIN reactivedb_databases() d ON p.seq = d.database_oid ORDER BY p.seq",
            CancellationToken.None).ToArrayAsync();

        string[] names = ["reactivedb", "Beta", FirstAlias, "zulu"];
        await Assert.That(rows.Length).IsEqualTo(names.Length);
        for (var index = 0; index < names.Length; index++)
        {
            await Assert.That(rows[index]["seq"]).IsEqualTo(index);
            await Assert.That(rows[index][IdentityColumn]).IsEqualTo(index);
            await Assert.That(rows[index]["name"]).IsEqualTo(names[index]);
            await Assert.That(rows[index]["database_name"]).IsEqualTo(names[index]);
        }
    }
}

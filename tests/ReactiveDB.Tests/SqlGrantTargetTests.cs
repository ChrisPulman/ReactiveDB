// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks privilege changes across grantors and grants on quoted names.</summary>
public sealed class SqlGrantTargetTests
{
    /// <summary>Two roles, one of which can delegate its privilege.</summary>
    private const string Setup = "CREATE TABLE t (id INTEGER); INSERT INTO t VALUES (1); CREATE ROLE lender; CREATE ROLE reader; "
        + "GRANT CONNECT ON DATABASE reactivedb TO lender, reader; GRANT USAGE ON SCHEMA main TO lender, reader; GRANT SELECT ON TABLE t TO lender WITH GRANT OPTION";

    /// <summary>Principal that receives the delegated grant.</summary>
    private const string Reader = "reader";

    /// <summary>Principal that delegates its grant.</summary>
    private const string Lender = "lender";

    /// <summary>Grant to the reader.</summary>
    private const string Share = "GRANT SELECT ON TABLE t TO reader";

    /// <summary>Query on the shared table.</summary>
    private const string Read = "SELECT id FROM t";

    /// <summary>The owner removes a privilege that another principal granted.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OwnerRevokesDelegatedGrant()
    {
        var token = CancellationToken.None;
        var database = await DelegateAsync(Share);
        _ = await database.ExecuteSqlAsync("REVOKE SELECT ON TABLE t FROM reader", token);
        await Assert.That(async () => await database.OpenSqlSession(Reader).QuerySql(Read, token).ToArrayAsync()).Throws<UnauthorizedAccessException>();
        await Assert.That(await database.OpenSqlSession(Lender).QuerySql(Read, token).CountAsync()).IsEqualTo(1);
    }

    /// <summary>The owner removes only the delegation that another principal granted.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OwnerRevokesDelegatedOption()
    {
        var token = CancellationToken.None;
        var database = await DelegateAsync("GRANT SELECT ON TABLE t TO reader WITH GRANT OPTION");
        _ = await database.ExecuteSqlAsync("CREATE ROLE third", token);
        var reader = database.OpenSqlSession(Reader);
        _ = await reader.ExecuteSqlAsync("GRANT SELECT ON TABLE t TO third", token);
        const string revoke = "REVOKE GRANT OPTION FOR SELECT ON TABLE t FROM reader";
        await Assert.That(async () => await database.ExecuteSqlAsync(revoke, token)).Throws<InvalidOperationException>();
        _ = await database.ExecuteSqlAsync($"{revoke} CASCADE", token);
        await Assert.That(await reader.QuerySql(Read, token).CountAsync()).IsEqualTo(1);
        await Assert.That(async () => await reader.ExecuteSqlAsync("GRANT SELECT ON TABLE t TO third", token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>A principal other than the owner removes only its own grants.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DelegateKeepsOwnerGrant()
    {
        var token = CancellationToken.None;
        var database = await DelegateAsync(Share);
        _ = await database.ExecuteSqlAsync(Share, token);
        var lender = database.OpenSqlSession(Lender);
        _ = await lender.ExecuteSqlAsync("REVOKE GRANT OPTION FOR SELECT ON TABLE t FROM reader", token);
        const string revoke = "REVOKE SELECT ON TABLE t FROM reader";
        _ = await lender.ExecuteSqlAsync(revoke, token);
        _ = await lender.ExecuteSqlAsync(revoke, token);
        await Assert.That(await database.OpenSqlSession(Reader).QuerySql(Read, token).CountAsync()).IsEqualTo(1);
    }

    /// <summary>Relations, macros and schemas with quoted names accept grants, which end with the object.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task QuotedNamesAcceptGrants()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await RunAsync(
            database,
            "CREATE SCHEMA \"S p\"; CREATE TABLE \"my t\" (id INTEGER); INSERT INTO \"my t\" VALUES (1); CREATE TABLE \"select\" (id INTEGER); "
            + "CREATE TABLE \"S p\".\"in ner\" (id INTEGER); CREATE VIEW \"my v\" AS SELECT id FROM \"my t\"; CREATE ROLE reader; "
            + "GRANT CONNECT ON DATABASE reactivedb TO reader; GRANT USAGE ON SCHEMA main TO reader; GRANT USAGE ON SCHEMA \"S p\" TO reader; "
            + "GRANT SELECT ON TABLE \"my t\" TO reader; GRANT SELECT ON TABLE \"select\" TO reader; GRANT SELECT ON TABLE \"S p\".\"in ner\" TO reader; "
            + "GRANT SELECT ON VIEW \"my v\" TO reader");
        var reader = database.OpenSqlSession(Reader);
        foreach (var query in new[] { "SELECT id FROM \"my t\"", "SELECT id FROM \"my v\"", "SELECT * FROM information_schema.schemata WHERE schema_name = 'S p'" })
        {
            await Assert.That(await reader.QuerySql(query, token).CountAsync()).IsEqualTo(1);
        }

        foreach (var query in new[] { "SELECT id FROM \"select\"", "SELECT id FROM \"S p\".\"in ner\"" })
        {
            await Assert.That(await reader.QuerySql(query, token).CountAsync()).IsEqualTo(0);
        }

        foreach (var statement in new[] { "GRANT SELECT ON TABLE \"no t\" TO reader", "GRANT EXECUTE ON FUNCTION \"no f\" TO reader", "GRANT SELECT ON TABLE temp.x TO reader" })
        {
            await Assert.That(async () => await database.ExecuteSqlAsync(statement, token)).Throws<UnauthorizedAccessException>();
        }

        _ = await database.ExecuteSqlAsync("DROP TABLE \"S p\".\"in ner\"", token);
        _ = await database.ExecuteSqlAsync("DROP SCHEMA \"S p\"", token);
        _ = await database.ExecuteSqlAsync("CREATE SCHEMA \"S p\"", token);
        await Assert.That(await reader.QuerySql("SELECT * FROM information_schema.schemata WHERE schema_name = 'S p'", token).CountAsync()).IsEqualTo(0);
    }

    /// <summary>Metadata of a restricted session names a granted view without its query, which can name hidden objects.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ViewTextIsHidden()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await RunAsync(database, $"{Setup}; CREATE VIEW v AS SELECT id FROM t WHERE id <> 77; GRANT SELECT ON VIEW v TO reader");
        const string query = "SELECT sql FROM information_schema.reactivedb_tables WHERE table_name = 'v'";
        await Assert.That((await database.OpenSqlSession(Reader).QuerySql(query, token).SingleAsync())["sql"]).IsNull();
        await Assert.That((string)(await database.Current.QuerySql(query, token).SingleAsync())["sql"]!).Contains("77");
    }

    /// <summary>Builds a database in which the delegate grants to the reader.</summary>
    /// <param name="grant">Statement of the delegate.</param>
    /// <returns>Database.</returns>
    private static async Task<Database> DelegateAsync(string grant)
    {
        var database = new Database();
        await RunAsync(database, Setup);
        _ = await database.OpenSqlSession(Lender).ExecuteSqlAsync(grant, CancellationToken.None);
        return database;
    }

    /// <summary>Runs one statement after the other, because a batch does not accept role statements.</summary>
    /// <param name="database">Database.</param>
    /// <param name="script">Statements without semicolons inside.</param>
    /// <returns>Completion.</returns>
    private static async Task RunAsync(Database database, string script)
    {
        foreach (var statement in script.Split(';'))
        {
            _ = await database.ExecuteSqlAsync(statement, CancellationToken.None);
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Tests.Data.Admin;

/// <summary>Checks accounts and rights of SQL Server, which has logins, users, refused rights and rights on columns.</summary>
public sealed class SqlServerAccessTests
{
    /// <summary>Account whose rights change.</summary>
    private const string Reader = "reader";

    /// <summary>Longest name of an account of the tests.</summary>
    private const int NameLength = 20;

    /// <summary>Objects and accounts without a login. One account gives a right that another one gave to it.</summary>
    private const string Script = """
        CREATE SCHEMA [odd ]] schema]
        GO
        CREATE TABLE [odd ]] schema].[a table] (id INT PRIMARY KEY, [the ]] name] NVARCHAR(20), price MONEY);
        CREATE TABLE dbo.items (id INT PRIMARY KEY);
        CREATE TYPE dbo.short_text FROM NVARCHAR(10);
        CREATE USER reader WITHOUT LOGIN; CREATE USER [the ]] giver] WITHOUT LOGIN; CREATE ROLE readers;
        GO
        CREATE PROCEDURE dbo.count_items AS SELECT COUNT(*) FROM dbo.items
        GO
        GRANT SELECT ([the ]] name], id), UPDATE ([the ]] name]) ON [odd ]] schema].[a table] TO reader;
        GRANT SELECT, INSERT ON dbo.items TO reader WITH GRANT OPTION;
        GRANT SELECT ON dbo.items TO [the ]] giver] WITH GRANT OPTION;
        DENY DELETE, UPDATE ON dbo.items TO reader;
        GRANT EXECUTE ON dbo.count_items TO reader;
        GRANT CONTROL ON SCHEMA::[odd ]] schema] TO reader;
        GRANT REFERENCES ON TYPE::dbo.short_text TO reader;
        GRANT ALTER ON ROLE::readers TO reader;
        GRANT CREATE TABLE, SHOWPLAN TO reader;
        GO
        EXECUTE AS USER = 'the ] giver'; GRANT SELECT ON dbo.items TO reader; REVERT
        """;

    /// <summary>An account without a password is a role, and one with a password can sign in and open the database.</summary>
    /// <param name="password">Password.</param>
    /// <param name="isPowerful">Whether the account creates databases and users.</param>
    /// <param name="expected">Script in one line.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", true, "CREATE ROLE [a ]] b];")]
    [Arguments("it's", false, "SET XACT_ABORT ON; BEGIN TRANSACTION; CREATE LOGIN [a ]] b] WITH PASSWORD = N'it''s'; CREATE USER [a ]] b] FOR LOGIN [a ]] b]; COMMIT;")]
    [Arguments(
        "it's",
        true,
        "SET XACT_ABORT ON; BEGIN TRANSACTION; CREATE LOGIN [a ]] b] WITH PASSWORD = N'it''s'; CREATE USER [a ]] b] FOR LOGIN [a ]] b]; ALTER SERVER ROLE dbcreator ADD MEMBER [a ]] b]; "
            + "ALTER SERVER ROLE securityadmin ADD MEMBER [a ]] b]; ALTER ROLE db_accessadmin ADD MEMBER [a ]] b]; COMMIT;")]
    public async Task AccountsAreCreated(string password, bool isPowerful, string expected) =>
        await Assert.That(SqlServerAccess.Create(new("a ] b", string.Empty, password, isPowerful, isPowerful), password).ReplaceLineEndings(" ")).IsEqualTo(expected);

    /// <summary>Every kind of right is listed and taken away as the list names it, and a refusal ends.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EveryRightIsTakenAway()
    {
        const int rows = 10;
        await using var scope = await AdminDatabase.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        var session = scope.Session;
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var rights = await ReadAsync(session);
        await Assert.That(rights.Count).IsEqualTo(rows);
        await Assert.That(rights.FindAll(static row => row.Flag(AdminNames.Denied)).ConvertAll(static row => row.Text(AdminNames.Rights))).IsEquivalentTo(["DELETE, UPDATE"]);
        await Assert.That(rights.FindAll(static row => row.Text(AdminNames.GivenBy) == "the ] giver").Count).IsEqualTo(1);
        await Assert.That(rights.FindAll(static row => row.Text(AdminNames.Column) == "the ] name").ConvertAll(static row => row.Text(AdminNames.Rights))).IsEquivalentTo(["SELECT, UPDATE"]);

        for (var left = rows; left > 0; left--)
        {
            _ = await session.ExecuteAsync(AccessSql.Revoke(session, rights[0], rights[0].Text(AdminNames.Rights)), CancellationToken.None);
            rights = await ReadAsync(session);
            await Assert.That(rights.Count).IsEqualTo(left - 1);
        }
    }

    /// <summary>Rights on a schema and on the database include tables that are created later, and everything includes the structure.</summary>
    /// <param name="kind">Kind of the target.</param>
    /// <param name="level">Rights.</param>
    /// <param name="allowed">Statements that must work.</param>
    /// <param name="refused">Statement that must fail, or an empty string.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(nameof(CatalogKind.Schema), nameof(GrantLevel.Read), "SELECT * FROM dbo.later", "INSERT INTO dbo.later VALUES (1)")]
    [Arguments(nameof(CatalogKind.Schema), nameof(GrantLevel.Change), "INSERT INTO dbo.later VALUES (1); UPDATE dbo.later SET id = 2; DELETE FROM dbo.later", "ALTER TABLE dbo.later ADD b INT")]
    [Arguments(nameof(CatalogKind.Schema), nameof(GrantLevel.All), "ALTER TABLE dbo.later ADD b INT; CREATE TABLE dbo.own (id INT); DROP TABLE dbo.own", "CREATE USER other WITHOUT LOGIN")]
    [Arguments(nameof(CatalogKind.Database), nameof(GrantLevel.Read), "SELECT * FROM dbo.later", "DELETE FROM dbo.later")]
    [Arguments(nameof(CatalogKind.Database), nameof(GrantLevel.All), "CREATE TABLE dbo.own (id INT); CREATE USER other WITHOUT LOGIN", "")]
    public async Task RightsIncludeLaterTables(string kind, string level, string allowed, string refused)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        var session = scope.Session;
        _ = await session.ExecuteAsync("CREATE USER reader WITHOUT LOGIN", CancellationToken.None);
        var target = new CatalogItem(Enum.Parse<CatalogKind>(kind), kind is nameof(CatalogKind.Schema) ? scope.Schema! : scope.Details.Database);
        _ = await session.ExecuteAsync(AccessSql.Grant(session, new(Reader, target, Enum.Parse<GrantLevel>(level), false, false)), CancellationToken.None);
        _ = await session.ExecuteAsync("CREATE TABLE dbo.later (id INT)", CancellationToken.None);
        _ = await session.ExecuteAsync($"EXECUTE AS USER = 'reader'; {allowed}; REVERT", CancellationToken.None);
        if (refused.Length != 0)
        {
            await Assert.That(async () => await session.ExecuteAsync($"EXECUTE AS USER = 'reader'; {refused}; REVERT", CancellationToken.None)).ThrowsException();
        }
    }

    /// <summary>An account without rights on the server reads every list that it may see. The others name the missing right.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LimitedAccountReadsLists()
    {
        await using var scope = await AdminDatabase.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        var session = scope.Session;
        var account = new NewAccount($"ui_{Guid.NewGuid():N}"[..NameLength], string.Empty, $"P {Guid.NewGuid():N}", false, false);
        _ = await session.ExecuteAsync(AccessSql.Create(session, account, false), CancellationToken.None);
        try
        {
            _ = await session.ExecuteAsync("CREATE TABLE items (id INT PRIMARY KEY)", CancellationToken.None);
            _ = await session.ExecuteAsync(AccessSql.Grant(session, new(account.Name, new(CatalogKind.Schema, scope.Schema!), GrantLevel.Read, false, false)), CancellationToken.None);
            await using var limited = await scope.AnotherAsync(account.Name, account.Password);
            var queries = ServerQueries.For(limited);
            AdminQuery?[] all =
            [
                queries.Server, queries.Tables, queries.Indexes, queries.Settings, queries.Databases, queries.Unused, queries.Sessions, queries.Locks, queries.Accounts, queries.Rights,
            ];
            foreach (var query in all)
            {
                if (query is null)
                {
                    continue;
                }

                try
                {
                    await Assert.That((await query.ReadAsync(limited, CancellationToken.None)).Columns.Count).IsGreaterThan(0);
                }
                catch (NotSupportedException error) when (query.Requirement.Length != 0)
                {
                    await Assert.That(error.Message).Contains("VIEW SERVER STATE");
                }
            }

            await Assert.That((await queries.Tables.ReadAsync(limited, CancellationToken.None)).Rows.Length).IsEqualTo(1);
            foreach (var query in new[] { queries.Sessions, queries.Statements, queries.Locks, queries.Unused })
            {
                await Assert.That(async () => await query!.ReadAsync(limited, CancellationToken.None)).Throws<NotSupportedException>().WithMessageContaining("VIEW SERVER STATE");
            }
        }
        finally
        {
            _ = await session.ExecuteAsync(AdminDatabase.RemovalSql(Servers.SqlServer, account.Name), CancellationToken.None);
        }
    }

    /// <summary>Reads the rights of the example account.</summary>
    /// <param name="session">Server.</param>
    /// <returns>The rows.</returns>
    private static async Task<List<AdminRow>> ReadAsync(ProviderSession session)
    {
        var table = await ServerQueries.For(session).Rights!.ReadAsync(session, CancellationToken.None);
        var rows = new List<AdminRow>();
        for (var index = 0; index < table.Rows.Length; index++)
        {
            if (table.Row(index).Text(AdminNames.User) == Reader)
            {
                rows.Add(table.Row(index));
            }
        }

        return rows;
    }
}

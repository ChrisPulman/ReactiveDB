// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Tests.Data.Admin;

/// <summary>Runs every administration query against the available servers.</summary>
public sealed class ServerQueriesTests
{
    /// <summary>Table of PostgreSQL whose keys come from a sequence.</summary>
    private const string NumberedPostgreSql = "CREATE TABLE numbered (id serial PRIMARY KEY, note text)";

    /// <summary>Table of MySQL and MariaDB that numbers its rows.</summary>
    private const string NumberedMySql = "CREATE TABLE numbered (id INT AUTO_INCREMENT PRIMARY KEY, note TEXT)";

    /// <summary>Table of SQL Server that numbers its rows.</summary>
    private const string NumberedSqlServer = "CREATE TABLE numbered (id INT IDENTITY PRIMARY KEY, note NVARCHAR(100))";

    /// <summary>Table with a key and two indexes, one of which is superfluous.</summary>
    private const string Items = "items";

    /// <summary>Longest name that every server accepts for an account.</summary>
    private const int NameLength = 20;

    /// <summary>Superfluous index.</summary>
    private const string Short = "ix_short";

    /// <summary>Script that creates the example.</summary>
    private const string Script = """
        CREATE TABLE items (id INTEGER PRIMARY KEY, a INTEGER, b VARCHAR(50)); CREATE TABLE plain (x INTEGER);
        CREATE INDEX ix_long ON items (a, b); CREATE INDEX ix_short ON items (a); INSERT INTO items VALUES (1, 2, 'x'), (2, 3, 'y');
        """;

    /// <summary>Indexes of PostgreSQL. A foreign key needs ux_a, and a partitioned table owns the indexes of its partition.</summary>
    private const string DifferentPostgreSql = """
        CREATE TABLE t (a INT, b TEXT, c TEXT); CREATE INDEX ix_long ON t (b, c); CREATE INDEX ix_short ON t (b); CREATE INDEX ix_down ON t (b DESC);
        CREATE INDEX ix_pattern ON t (b text_pattern_ops); CREATE INDEX ix_c ON t (b COLLATE "C"); CREATE INDEX ix_low_a ON t (lower(b)); CREATE INDEX ix_low_b ON t (lower(b));
        CREATE TABLE parent (x INT); CREATE UNIQUE INDEX ux_a ON parent (x); CREATE UNIQUE INDEX ux_b ON parent (x); CREATE TABLE child (x INT REFERENCES parent (x));
        CREATE TABLE p (a INT, b INT) PARTITION BY RANGE (a); CREATE TABLE p1 PARTITION OF p FOR VALUES FROM (0) TO (9); CREATE INDEX ix_part ON p (a); CREATE INDEX ix_part_long ON p (a, b);
        """;

    /// <summary>Indexes of MySQL and MariaDB. A full-text index only finds words in all of its columns together.</summary>
    private const string DifferentMySql = """
        CREATE TABLE t (id INT PRIMARY KEY, a VARCHAR(50), b VARCHAR(50), c INT, d INT, FULLTEXT ft_a (a), FULLTEXT ft_ab (a, b), FULLTEXT ft_ba (b, a), KEY ix_long (c, d), KEY ix_short (c),
            KEY ix_down (c DESC));
        """;

    /// <summary>Indexes of SQL Server. One with other columns, a condition or another kind of storage does something else.</summary>
    private const string DifferentSqlServer = """
        CREATE TABLE t (id INT PRIMARY KEY, a VARCHAR(50), b VARCHAR(50), c INT, d INT); CREATE INDEX ix_long ON t (c, d); CREATE INDEX ix_short ON t (c); CREATE INDEX ix_down ON t (c DESC);
        CREATE INDEX ix_some ON t (c) WHERE d > 1; CREATE INDEX ix_more ON t (c) INCLUDE (a); CREATE UNIQUE INDEX ux_a ON t (a, b, c); CREATE NONCLUSTERED COLUMNSTORE INDEX ix_store ON t (c, d);
        CREATE INDEX ix_same ON t (d); CREATE INDEX ix_same_too ON t (d);
        """;

    /// <summary>Time to wait for a session to appear.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Every list has a value for each title, and the lists contain the example.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task EveryListMatchesItsTitles(string adapter)
    {
        await using var scope = await AdminDatabase.OpenAsync(adapter);
        var session = scope.Session;
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var queries = ServerQueries.For(session);
        foreach (var query in Each(queries))
        {
            var table = await TryReadAsync(query, session);
            foreach (var row in table?.Rows ?? [])
            {
                await Assert.That(row.Length).IsEqualTo(query.Columns.Length).Because(query.Sql);
            }
        }

        await Assert.That(AdminFact.From(await queries.Server.ReadAsync(session, CancellationToken.None))).IsNotEmpty();
        var tables = await queries.Tables.ReadAsync(session, CancellationToken.None);
        await Assert.That(Find(tables, AdminNames.Table, Items).Flag("Primary key")).IsTrue();
        await Assert.That(Find(tables, AdminNames.Table, "plain").Flag("Primary key")).IsFalse();
        var advice = await queries.AdviseAsync(session, CancellationToken.None);
        await Assert.That(advice.Rows.Length).IsEqualTo(1);
        await Assert.That(Find(advice, AdminNames.Index, Short).Text(IndexAdvice.KeptBy)).IsEqualTo("ix_long");
        await Assert.That(await queries.CheckAsync(session, CancellationToken.None)).IsNotEmpty();
    }

    /// <summary>SQL Server adds space to its files in large steps, which is not a problem, and an index lists its keys before the values that it only stores.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlServerListsAreCorrect()
    {
        await using var scope = await AdminDatabase.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        const string grow = """
            CREATE TABLE wide (a INT NOT NULL, b INT NOT NULL PRIMARY KEY, c CHAR(1000) DEFAULT 'x');
            CREATE INDEX ix_stored ON wide (b) INCLUDE (a); INSERT INTO wide (a, b) SELECT TOP (12000) 1, ROW_NUMBER() OVER (ORDER BY c.object_id) FROM sys.all_columns AS c CROSS JOIN sys.schemas
            """;
        var session = scope.Session;
        _ = await session.ExecuteAsync(grow, CancellationToken.None);
        var queries = ServerQueries.For(session);
        var indexes = await queries.Indexes.ReadAsync(session, CancellationToken.None);
        await Assert.That(Find(indexes, AdminNames.Index, "ix_stored").Text(AdminNames.Columns)).IsEqualTo("b, a");
        foreach (var finding in await queries.CheckAsync(session, CancellationToken.None))
        {
            await Assert.That(finding.Title).DoesNotContain("unused");
        }
    }

    /// <summary>A waiting session names the one that blocks it.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task BlockingSessionsAreNamed(string adapter)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        var session = scope.Session;
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var queries = ServerQueries.For(session);
        await using var holder = session.OpenChannel();
        await foreach (var _ in holder.ExecuteAsync(ServerSql.For(adapter, "BEGIN; UPDATE items SET a = 9 WHERE id = 1;"), ExecutionOptions.Everything, CancellationToken.None))
        {
            // The open transaction keeps the lock of the row.
        }

        const string blocked = "UPDATE items SET a = 10 WHERE id = 1";
        var waiting = session.ExecuteAsync(blocked, CancellationToken.None).AsTask();
        using var limit = new CancellationTokenSource(Limit);
        AdminRow? found = null;
        while (found is null)
        {
            var locks = await queries.Locks!.ReadAsync(session, limit.Token);
            for (var index = 0; index < locks.Rows.Length; index++)
            {
                var row = locks.Row(index);
                found = row.Text(AdminNames.BlockedBy).Length != 0 && row.Text(AdminNames.Statement).Contains(blocked, StringComparison.Ordinal) ? row : found;
            }
        }

        var sessions = await queries.Sessions!.ReadAsync(session, limit.Token);
        await Assert.That(Find(sessions, AdminNames.Session, found.Text(AdminNames.Session)).Text(AdminNames.Statement)).Contains(blocked);
        await holder.DisposeAsync();
        await Assert.That((await waiting).Affected).IsEqualTo(1);
    }

    /// <summary>Every maintenance statement runs on a table and on all tables, and its answer names each table once.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    public async Task MaintenanceStatementsRun(string adapter)
    {
        await using var scope = await AdminDatabase.OpenAsync(adapter);
        var session = scope.Session;
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        List<string> names = [session.Dialect.Relation(new(CatalogKind.Table, Items, scope.Schema)), session.Dialect.Relation(new(CatalogKind.Table, "a, b; c", scope.Schema))];
        _ = await session.ExecuteAsync($"CREATE TABLE {names[1]} (id INT)", CancellationToken.None);
        foreach (var task in MaintenanceTask.For(session))
        {
            var statements = task.Write(string.Empty, names);
            var answers = new List<string>();
            foreach (var statement in statements)
            {
                var result = await session.ExecuteAsync(statement, CancellationToken.None);
                answers.Add(result.Rows is null ? string.Empty : await MaintenanceAnswer.ReadAsync(result.Rows, CancellationToken.None));
            }

            var answer = string.Join(Environment.NewLine, answers);
            await Assert.That(answer).DoesNotContain("busy").And.DoesNotContain("Msg_text");
            await Assert.That(answer.Contains(".a, b; c: ", StringComparison.Ordinal)).IsEqualTo(adapter is Servers.MySql);
            if (task.Table is not null)
            {
                _ = await session.ExecuteAsync(task.Write(names[0], names)[0], CancellationToken.None);
            }
        }

        await Assert.That(MaintenanceTask.Statistics(session).Write(names[0], names)[0]).StartsWith(adapter is Servers.SqlServer ? "UPDATE STATISTICS" : "ANALYZE");
    }

    /// <summary>A new user can use the rights that a form gives and loses those that it takes away.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task RightsCanBeGivenAndTaken(string adapter)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        var session = scope.Session;
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var name = $"ui_{Guid.NewGuid():N}"[..NameLength];
        var account = new NewAccount(name, "%", $"it's {Guid.NewGuid():N}", false, false);
        await Assert.That(AccessSql.Create(session, account, true)).DoesNotContain(account.Password[1..]).And.Contains(AccessSql.Hidden);
        _ = await session.ExecuteAsync(AccessSql.Create(session, account, false), CancellationToken.None);
        var listed = adapter is Servers.MySql ? $"'{name}'@'%'" : name;
        try
        {
            var queries = ServerQueries.For(session);
            _ = Find(await queries.Accounts!.ReadAsync(session, CancellationToken.None), AdminNames.User, listed);
            var target = new CatalogItem(adapter is Servers.MySql ? CatalogKind.Database : CatalogKind.Schema, scope.Schema!);
            _ = await session.ExecuteAsync(AccessSql.Grant(session, new(listed, target, GrantLevel.Change, false, true)), CancellationToken.None);
            await using (var user = await scope.AnotherAsync(name, account.Password))
            {
                await Assert.That((await user.ExecuteAsync("DELETE FROM items WHERE id = 2", CancellationToken.None)).Affected).IsEqualTo(1);
                _ = await session.ExecuteAsync(Numbered(adapter), CancellationToken.None);
                await Assert.That((await user.ExecuteAsync("INSERT INTO numbered (note) VALUES ('new')", CancellationToken.None)).Affected).IsEqualTo(1);
            }

            var rights = await queries.Rights!.ReadAsync(session, CancellationToken.None);
            for (var index = 0; index < rights.Rows.Length; index++)
            {
                var row = rights.Row(index);
                if (row.Text(AdminNames.User) != listed)
                {
                    continue;
                }

                await Assert.That(row.Text(AdminNames.Rights)).IsNotEmpty();
                _ = await session.ExecuteAsync(AccessSql.Revoke(session, row, row.Text(AdminNames.Rights)), CancellationToken.None);
            }

            var left = await queries.Rights!.ReadAsync(session, CancellationToken.None);
            await Assert.That(Array.FindAll(left.Rows, row => Equals(row[0], listed))).IsEmpty();
            if (adapter is Servers.SqlServer)
            {
                // Opening the database is a right that the server gave with the account and that was taken away with the others.
                await Assert.That(async () => await scope.AnotherAsync(name, account.Password)).ThrowsException();
                _ = await session.ExecuteAsync($"GRANT CONNECT TO {name}", CancellationToken.None);
            }

            _ = await session.ExecuteAsync(AccessSql.Grant(session, new(listed, new(CatalogKind.Table, Items, scope.Schema), GrantLevel.Read, false, false)), CancellationToken.None);
            await using var reader = await scope.AnotherAsync(name, account.Password);
            await Assert.That(async () => await reader.ExecuteAsync("DELETE FROM items", CancellationToken.None)).ThrowsException();
            _ = await session.ExecuteAsync("CREATE TABLE later (id INT)", CancellationToken.None);
            await Assert.That(async () => await reader.ExecuteAsync("INSERT INTO later VALUES (1)", CancellationToken.None)).ThrowsException();
        }
        finally
        {
            _ = await session.ExecuteAsync(AdminDatabase.RemovalSql(adapter, adapter is Servers.MySql ? listed : name), CancellationToken.None);
        }
    }

    /// <summary>Indexes that sort, compare or search in another way, or that something else needs, are not called superfluous.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <param name="script">Tables and indexes.</param>
    /// <param name="expected">Superfluous indexes in alphabetical order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Servers.PostgreSql, DifferentPostgreSql, "ix_low_b, ix_part, ix_short, ux_b")]
    [Arguments(Servers.MySql, DifferentMySql, "ft_ba, ix_short")]
    [Arguments(Servers.SqlServer, DifferentSqlServer, "ix_same_too, ix_short")]
    [Arguments(Servers.Sqlite, "CREATE TABLE t (a TEXT, b TEXT); CREATE INDEX i1 ON t (a, b); CREATE INDEX i2 ON t (a COLLATE NOCASE); CREATE INDEX i3 ON t (a DESC); CREATE INDEX i4 ON t (a);", "i4")]
    public async Task DifferentIndexesAreKept(string adapter, string script, string expected)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        _ = await scope.Session.ExecuteAsync(script, CancellationToken.None);
        var advice = await ServerQueries.For(scope.Session).AdviseAsync(scope.Session, CancellationToken.None);
        var names = new List<string>();
        for (var index = 0; index < advice.Rows.Length; index++)
        {
            names.Add(advice.Row(index).Text(AdminNames.Index));
        }

        names.Sort(StringComparer.Ordinal);
        await Assert.That(string.Join(", ", names)).IsEqualTo(expected);
    }

    /// <summary>Accounts whose names contain quotes and the character before the computer are recognized and get rights, and so do roles.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.Remote))]
    public async Task OddAccountsGetRights(string adapter)
    {
        await using var scope = await AdminDatabase.TryOpenAsync(adapter);
        if (scope is null)
        {
            return;
        }

        var session = scope.Session;
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var isMySql = adapter is Servers.MySql;
        var name = $"o'x@\"y\" {Guid.NewGuid():N}"[..NameLength];
        var account = new NewAccount(name, "%", $"P {Guid.NewGuid():N}", false, false);
        var user = isMySql ? $"{session.Dialect.Literal(name)}@'%'" : session.Provider.Quote(name);
        var role = $"r'{Guid.NewGuid():N}"[..NameLength];
        var quoted = isMySql ? session.Dialect.Literal(role) : session.Provider.Quote(role);
        _ = await session.ExecuteAsync($"{AccessSql.Create(session, account, false)} CREATE ROLE {quoted}", CancellationToken.None);
        try
        {
            var queries = ServerQueries.For(session);
            foreach (var part in new[] { name, role })
            {
                var listed = FindPart(await queries.Accounts!.ReadAsync(session, CancellationToken.None), part).Text(AdminNames.User);
                _ = await session.ExecuteAsync(AccessSql.Grant(session, new(listed, new(CatalogKind.Table, Items, scope.Schema), GrantLevel.Read, false, false)), CancellationToken.None);
                var rights = FindPart(await queries.Rights!.ReadAsync(session, CancellationToken.None), part);
                _ = await session.ExecuteAsync(AccessSql.Revoke(session, rights, rights.Text(AdminNames.Rights)), CancellationToken.None);
            }

            if (isMySql)
            {
                _ = await session.ExecuteAsync($"GRANT SELECT ON {scope.Schema}.* TO {user}", CancellationToken.None);
                await using var other = await scope.AnotherAsync(name, account.Password);
                await Assert.That(FindPart(await queries.Accounts!.ReadAsync(other, CancellationToken.None), name).Flag("You")).IsTrue();
            }
        }
        finally
        {
            var removal = adapter is Servers.PostgreSql ? AdminDatabase.RemovalSql(adapter, quoted) : $"DROP ROLE {quoted}";
            _ = await session.ExecuteAsync($"{AdminDatabase.RemovalSql(adapter, user)}; {removal}", CancellationToken.None);
        }
    }

    /// <summary>Lists every query of a source.</summary>
    /// <param name="queries">Queries.</param>
    /// <returns>Those with titles.</returns>
    private static List<AdminQuery> Each(ServerQueries queries)
    {
        AdminQuery?[] all =
        [
            queries.Server, queries.Tables, queries.Indexes, queries.Settings, queries.Databases, queries.Unused, queries.Sessions, queries.Locks, queries.Statements, queries.Extensions,
            queries.Accounts, queries.Rights,
        ];
        var present = new List<AdminQuery>();
        foreach (var query in all)
        {
            if (query is not null)
            {
                present.Add(query);
            }
        }

        return present;
    }

    /// <summary>Reads a list that the server may not offer.</summary>
    /// <param name="query">Query.</param>
    /// <param name="session">Server.</param>
    /// <returns>The list, or null when the server does not collect it.</returns>
    private static async Task<AdminTable?> TryReadAsync(AdminQuery query, ProviderSession session)
    {
        try
        {
            return await query.ReadAsync(session, CancellationToken.None);
        }
        catch (NotSupportedException error) when (query.Requirement.Length != 0 && error.Message == query.Requirement)
        {
            return null;
        }
    }

    /// <summary>Finds a row by a value.</summary>
    /// <param name="table">List.</param>
    /// <param name="title">Column.</param>
    /// <param name="value">Value.</param>
    /// <returns>The row.</returns>
    /// <exception cref="InvalidOperationException">No row has the value.</exception>
    private static AdminRow Find(AdminTable table, string title, string value)
    {
        for (var index = 0; index < table.Rows.Length; index++)
        {
            if (table.Row(index).Text(title) == value)
            {
                return table.Row(index);
            }
        }

        throw new InvalidOperationException($"No row has the {title} '{value}'.");
    }

    /// <summary>Finds the row of an account by a part of its text.</summary>
    /// <param name="table">Accounts or rights.</param>
    /// <param name="part">Part of the account.</param>
    /// <returns>The row.</returns>
    /// <exception cref="InvalidOperationException">No row contains the text.</exception>
    private static AdminRow FindPart(AdminTable table, string part)
    {
        for (var index = 0; index < table.Rows.Length; index++)
        {
            if (table.Row(index).Text(AdminNames.User).Contains(part, StringComparison.Ordinal))
            {
                return table.Row(index);
            }
        }

        throw new InvalidOperationException($"No account contains '{part}'.");
    }

    /// <summary>Writes the statement that creates a table with numbered rows.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>The statement.</returns>
    private static string Numbered(string adapter) => adapter switch
    {
        Servers.MySql => NumberedMySql,
        Servers.SqlServer => NumberedSqlServer,
        _ => NumberedPostgreSql,
    };
}

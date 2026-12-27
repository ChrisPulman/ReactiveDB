// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mutation authorization and grant cleanup at catalog boundaries.</summary>
public sealed class SqlRoleMutationCoverageTests
{
    /// <summary>Principal for restricted mutations.</summary>
    private const string Writer = "writer";

    /// <summary>Maximum time for one mutation scenario.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);

    /// <summary>Rejects privileges that do not apply to their resolved target.</summary>
    /// <param name="statement">An incompatible permission statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("grant execute on table entries to writer")]
    [Arguments("grant select on database reactivedb to writer")]
    [Arguments("grant insert on schema main to writer")]
    [Arguments("grant select on function abs to writer")]
    [Arguments("grant select on destination \"out.csv\" to writer")]
    public async Task InvalidPrivilegeKindIsRejected(string statement)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var database = await CreateAsync(timeout.Token);
        await Assert.That(async () => await database.ExecuteSqlAsync(statement, timeout.Token)).Throws<FormatException>();
    }

    /// <summary>Constant assignments need UPDATE without SELECT, including SQL keyword literals.</summary>
    /// <param name="literal">One SQL literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("NULL")]
    [Arguments("TRUE")]
    [Arguments("FALSE")]
    [Arguments("'text'")]
    [Arguments("17")]
    public async Task LiteralAssignmentsDoNotRequireSelect(string literal)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create table values_to_write (value varchar)", token);
        _ = await database.ExecuteSqlAsync("insert into values_to_write values ('before')", token);
        _ = await database.ExecuteSqlAsync("grant update on table values_to_write to writer", token);
        await Assert.That(await database.OpenSqlSession(Writer).ExecuteSqlAsync($"update values_to_write set value = {literal}", token)).IsEqualTo(1);
    }

    /// <summary>Table grants follow a rename and do not survive a subsequent drop.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TableRenameMovesGrantAndDropRemovesIt()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("grant select on table entries to writer", token);
        _ = await database.ExecuteSqlAsync("alter table entries add column detail varchar", token);
        _ = await database.ExecuteSqlAsync("alter table entries rename to moved", token);
        var session = database.OpenSqlSession(Writer);
        await Assert.That((await session.QuerySql("select * from moved", token).ToArrayAsync(token)).Length).IsEqualTo(1);
        _ = await database.ExecuteSqlAsync("drop table moved", token);
        _ = await database.ExecuteSqlAsync("create table moved (id integer)", token);
        await Assert.That(async () => await session.QuerySql("select * from moved", token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Prevents a grant from binding to the wrong object kind or to a private temporary relation.</summary>
    /// <param name="statement">Statement naming an unavailable grant target.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("grant select on table report_view to writer")]
    [Arguments("grant select on table missing_table to writer")]
    [Arguments("grant select on view entries to writer")]
    [Arguments("grant select on table temp.pending_rows to writer")]
    [Arguments("grant use on destination \" \" to writer")]
    public async Task GrantsRejectUnavailableTargets(string statement)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create view report_view as select * from entries", token);
        _ = await database.ExecuteSqlAsync("create temp table pending_rows (id integer)", token);
        await Assert.That(async () => await database.ExecuteSqlAsync(statement, token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Requires DELETE before an INSERT can replace an existing row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacingExistingRowRequiresDeleteGrant()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("grant insert, select on table entries to writer", token);
        var session = database.OpenSqlSession(Writer);
        const string replace = "insert or replace into entries values (1)";
        await Assert.That(async () => await session.ExecuteSqlAsync(replace, token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync("grant delete on table entries to writer", token);
        await Assert.That(await session.ExecuteSqlAsync(replace, token)).IsEqualTo(1);
    }

    /// <summary>Renaming an invoker view with no grants leaves its source authorization intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UngrantedInvokerViewRenameDoesNotCreateGrant()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create view private_view as select * from entries", token);
        _ = await database.ExecuteSqlAsync("alter view private_view rename to moved_view", token);
        await Assert.That(async () => await database.OpenSqlSession(Writer).QuerySql("select * from moved_view", token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Dropping a macro removes its grant before recreation under the same name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MacroDropRemovesExecutionGrant()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        const string create = "create macro increment_value(x) as x + 1";
        _ = await database.ExecuteSqlAsync(create, token);
        _ = await database.ExecuteSqlAsync("grant execute on macro increment_value to writer", token);
        var session = database.OpenSqlSession(Writer);
        await Assert.That((await session.QuerySql("select increment_value(1)", token).ToArrayAsync(token)).Length).IsEqualTo(1);
        _ = await database.ExecuteSqlAsync("drop macro increment_value", token);
        _ = await database.ExecuteSqlAsync(create, token);
        await Assert.That(async () => await session.QuerySql("select increment_value(1)", token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Dropping a schema removes both schema usage and contained macro execution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SchemaDropRemovesContainedGrants()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create schema reporting", token);
        _ = await database.ExecuteSqlAsync("create macro reporting.increment_value(x) as x + 1", token);
        _ = await database.ExecuteSqlAsync("grant usage on schema reporting to writer", token);
        _ = await database.ExecuteSqlAsync("grant execute on macro reporting.increment_value to writer", token);
        _ = await database.ExecuteSqlAsync("drop schema reporting cascade", token);
        _ = await database.ExecuteSqlAsync("create schema reporting", token);
        _ = await database.ExecuteSqlAsync("create macro reporting.increment_value(x) as x + 1", token);
        var session = database.OpenSqlSession(Writer);
        await Assert.That(async () => await session.QuerySql("select reporting.increment_value(1)", token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync("grant usage on schema reporting to writer", token);
        await Assert.That(async () => await session.QuerySql("select reporting.increment_value(1)", token).ToArrayAsync(token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Restricted writes cannot trigger referential work on other tables.</summary>
    /// <param name="statement">Mutation on a referenced parent.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("insert into entries values (2)")]
    [Arguments("update entries set id = 2")]
    [Arguments("delete from entries")]
    public async Task RelatedTableMutationIsDenied(string statement)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create table child (id integer references entries(id))", token);
        _ = await database.ExecuteSqlAsync("grant insert, update, delete on table entries to writer", token);
        await Assert.That(async () => await database.OpenSqlSession(Writer).ExecuteSqlAsync(statement, token)).Throws<UnauthorizedAccessException>();
        await Assert.That((await database.Current.QuerySql("select * from entries", token).ToArrayAsync(token)).Length).IsEqualTo(1);
    }

    /// <summary>Host file access cannot authorize wildcard or referential imports.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CopyDeniesQuestionWildcardAndRelatedTarget() => SqlCatalogTestHelpers.WithPathAsync(async path =>
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        database.FileTransferRoot = Path.GetDirectoryName(path);
        _ = await database.ExecuteSqlAsync("create table child (id integer references entries(id))", token);
        _ = await database.ExecuteSqlAsync("grant insert on table entries to writer", token);
        _ = await database.ExecuteSqlAsync("grant use on destination \"missing.csv\" to writer", token);
        var session = database.OpenSqlSession(Writer);
        await Assert.That(async () => await session.ExecuteSqlAsync("copy entries from '?.csv' (format csv)", token)).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await session.ExecuteSqlAsync("copy entries from 'missing.csv' (format csv)", token)).Throws<UnauthorizedAccessException>();
    });

    /// <summary>Creates a connected principal and a single protected row.</summary>
    /// <param name="token">Cancellation.</param>
    /// <returns>The seeded database.</returns>
    private static async Task<Database> CreateAsync(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("create table entries (id integer primary key)", token);
        _ = await database.ExecuteSqlAsync("insert into entries values (1)", token);
        _ = await database.ExecuteSqlAsync("create role writer", token);
        _ = await database.ExecuteSqlAsync("grant connect on database reactivedb to writer", token);
        _ = await database.ExecuteSqlAsync("grant usage on schema main to writer", token);
        return database;
    }
}

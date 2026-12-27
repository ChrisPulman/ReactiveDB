// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises authorization at SQL binding and result delivery boundaries.</summary>
public sealed class SqlRoleTests
{
    /// <summary>Grants execution access to the absolute value function.</summary>
    private const string GrantAbs = "grant execute on function abs to reader";

    /// <summary>Grants read access to the seeded table.</summary>
    private const string GrantEntries = "grant select on table entries to reader";

    /// <summary>Grants read access to the view over the seeded table.</summary>
    private const string GrantIndirect = "grant select on view indirect to reader";

    /// <summary>Grants read access to the definer projection.</summary>
    private const string GrantPublished = "grant select on view published to reader";

    /// <summary>Principal used by the scenarios.</summary>
    private const string Reader = "reader";

    /// <summary>Reads the seeded table.</summary>
    private const string ReadEntries = "select * from entries";

    /// <summary>Number of seeded rows.</summary>
    private const int EntryCount = 2;

    /// <summary>Bound on each asynchronous test scenario.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);

    /// <summary>Checks that readers see committed grants and concurrent writers preserve both grants.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcurrentGrantsAndQueries()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        var session = database.OpenSqlSession(Reader);
        var staged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        const int maximumAttempts = 2;
        var first = database.WriteWithRetryAsync(
            async (transaction, attempt, cancellation) =>
            {
                _ = await transaction.ExecuteSqlAsync(GrantEntries, cancellation);
                _ = staged.TrySetResult();
                await release.Task.WaitAsync(cancellation);
            },
            new(maximumAttempts, TimeSpan.Zero, Deadline),
            token).AsTask();
        await staged.Task.WaitAsync(token);
        try
        {
            _ = await database.ExecuteSqlAsync(GrantIndirect, token);
            await Assert.That(async () => await ReadAsync(session, ReadEntries, token)).Throws<UnauthorizedAccessException>();
        }
        finally
        {
            release.SetResult();
            _ = await first;
        }

        await Assert.That(await ReadAsync(session, "select * from indirect", token)).IsEqualTo(EntryCount);
    }

    /// <summary>Checks that every query surface uses the same failure for unavailable sources.</summary>
    /// <param name="query">SQL query for the restricted session.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("table entries")]
    [Arguments("from entries select id")]
    [Arguments("select (select id from entries where id = 1)")]
    [Arguments("select 1 where exists (select 1 from entries)")]
    [Arguments("select 1 where 1 in (select id from entries)")]
    [Arguments("select * from entry_macro()")]
    [Arguments("explain select * from entries")]
    [Arguments("describe entries")]
    [Arguments("select * from linked.main.entries")]
    [Arguments("select * from information_schema.sequences")]
    [Arguments("select nextval('counter')")]
    [Arguments("execute missing_statement")]
    public async Task UnavailableQueryUsesGenericDenial(string query)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create macro entry_macro() as table select * from entries", token);
        _ = await database.ExecuteSqlAsync("grant execute on macro entry_macro to reader", token);
        _ = await database.ExecuteSqlAsync("create sequence counter", token);
        var session = database.OpenSqlSession(Reader);
        await Assert.That(async () => await ReadAsync(session, query, token))
            .Throws<UnauthorizedAccessException>().WithMessage(SqlSecurityCatalog.Denied().Message);
    }

    /// <summary>Checks that restricted statements cannot change the catalog or reach unreadable mutation sources.</summary>
    /// <param name="statement">SQL statement for the restricted session.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("create table unauthorized (id integer)")]
    [Arguments("drop table entries")]
    [Arguments("alter table entries add column extra integer")]
    [Arguments("create role unauthorized")]
    [Arguments("grant select on table entries to reader")]
    [Arguments("attach 'linked.rdb' as linked")]
    [Arguments("set schema = 'main'")]
    [Arguments("truncate table entries")]
    [Arguments("merge into writable as w using entries as e on w.id = e.id when not matched then insert values (e.id)")]
    [Arguments("with input as (select id from writable) merge into writable as w using input as i on w.id = i.id when matched then delete")]
    [Arguments("create sequence denied_counter")]
    [Arguments("create view denied_view as select id from entries")]
    [Arguments("create macro denied_macro(x) as x + 1")]
    [Arguments("create index denied_index on entries (id)")]
    [Arguments("export database 'private_export' (format csv)")]
    [Arguments("import database 'private_export'")]
    [Arguments("insert into writable select id from entries")]
    [Arguments("with input as (select id from entries) insert into writable select id from input")]
    [Arguments("update writable set id = (select id from entries where id = 1)")]
    [Arguments("delete from writable where exists (select id from entries)")]
    [Arguments("copy entries to 'private.csv' (format csv)")]
    [Arguments("deallocate missing_statement")]
    [Arguments("prepare invalid (integer not null) as select ?")]
    public async Task UnavailableStatementUsesGenericDenial(string statement)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create table writable (id integer)", token);
        _ = await database.ExecuteSqlAsync("insert into writable values (10)", token);
        _ = await database.ExecuteSqlAsync("grant select, insert, update, delete on table writable to reader", token);
        var session = database.OpenSqlSession(Reader);
        await Assert.That(async () => await session.ExecuteSqlAsync(statement, token))
            .Throws<UnauthorizedAccessException>().WithMessage(SqlSecurityCatalog.Denied().Message);
        await Assert.That(await ReadAsync(session, "select id from writable where id = 10", token)).IsEqualTo(1);
        await Assert.That(await ReadAsync(session, "select id from writable", token)).IsEqualTo(1);
    }

    /// <summary>Revocation terminates a prepared query, a reader and a watch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RevocationStopsDelivery()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        _ = await database.ExecuteSqlAsync(GrantIndirect, token);
        var session = database.OpenSqlSession(Reader);
        _ = await session.ExecuteSqlAsync("prepare read_entries as select * from indirect", token);
        await using var reader = session.QuerySql("select * from entries order by id", token).GetAsyncEnumerator(token);
        await using var watch = session.WatchQueryAsync("select * from indirect", token).GetAsyncEnumerator(token);
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await Assert.That(await watch.MoveNextAsync()).IsTrue();

        _ = await database.ExecuteSqlAsync("revoke select on table entries from reader", token);
        await Assert.That(async () => await reader.MoveNextAsync()).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await watch.MoveNextAsync()).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await ReadAsync(session, "execute read_entries", token)).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await ReadAsync(session, ReadEntries, token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Caller-authorized views and nested SQL depend on underlying grants.</summary>
    /// <param name="query">Restricted query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ReadEntries)]
    [Arguments("select * from indirect")]
    [Arguments("select * from outer_view")]
    [Arguments("select * from (select * from entries) AS input")]
    [Arguments("with x AS (select * from entries) select * from x")]
    [Arguments("with recursive x AS (select id from entries union all select id + 1 from x where id < 2) select * from x")]
    [Arguments("select * from query_table(['entries', 'entries'])")]
    public async Task RequiresUnderlyingRead(string query)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync(GrantIndirect, token);
        _ = await database.ExecuteSqlAsync("grant select on view outer_view to reader", token);
        var session = database.OpenSqlSession(Reader);
        await Assert.That(async () => await ReadAsync(session, query, token)).Throws<UnauthorizedAccessException>();

        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        await Assert.That(await ReadAsync(session, query, token)).IsGreaterThan(0);
    }

    /// <summary>Checks membership cycles, role dependencies and privilege delegation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DelegationAndMembership()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create role delegate_role", token);
        _ = await database.ExecuteSqlAsync("grant reader to delegate_role", token);
        _ = await database.ExecuteSqlAsync("grant select on table entries to delegate_role with grant option", token);
        var session = database.OpenSqlSession("delegate_role");
        _ = await session.ExecuteSqlAsync(GrantEntries, token);
        await Assert.That(await ReadAsync(database.OpenSqlSession(Reader), ReadEntries, token)).IsEqualTo(EntryCount);
        await Assert.That(async () => await database.ExecuteSqlAsync("grant delegate_role to reader", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("drop role delegate_role", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("revoke select on table entries from delegate_role restrict", token)).Throws<InvalidOperationException>();
        _ = await database.ExecuteSqlAsync("revoke grant option for select on table entries from delegate_role cascade", token);
        await Assert.That(await ReadAsync(session, ReadEntries, token)).IsEqualTo(EntryCount);
        await Assert.That(async () => await ReadAsync(database.OpenSqlSession(Reader), ReadEntries, token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Checks that an update reading its input needs SELECT as well as UPDATE.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MutationPrivilegesAreIndependent()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        var session = database.OpenSqlSession(Reader);
        await Assert.That(async () => await session.ExecuteSqlAsync("insert into entries values (3)", token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync("grant insert, update, delete on table entries to reader", token);
        await Assert.That(await session.ExecuteSqlAsync("insert into entries values (3)", token)).IsEqualTo(1);
        await Assert.That(async () => await session.ExecuteSqlAsync("update entries set id = id + 10", token)).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await session.ExecuteSqlAsync("delete from entries where id = 3", token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        await Assert.That(await session.ExecuteSqlAsync("update entries set id = id + 10 where id = 3", token)).IsEqualTo(1);
        await Assert.That(await session.ExecuteSqlAsync("delete from entries where id = 13", token)).IsEqualTo(1);
    }

    /// <summary>Checks function and macro execution independently from table access.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiresExecute()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create macro plus_one(x) as x + 1", token);
        var session = database.OpenSqlSession(Reader);
        await Assert.That(async () => await ReadAsync(session, "select abs(-1)", token)).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await ReadAsync(session, "select plus_one(1)", token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync(GrantAbs, token);
        _ = await database.ExecuteSqlAsync("grant execute on macro plus_one to reader", token);
        await Assert.That(await ReadAsync(session, "select abs(-1)", token)).IsEqualTo(1);
        await Assert.That(await ReadAsync(session, "select plus_one(1)", token)).IsEqualTo(1);
    }

    /// <summary>Checks that prepared reads bind arguments and resolve sources under the caller's current grants.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedArgumentsAndSourcesRequirePermission()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        var reader = database.OpenSqlSession(Reader);
        const string invocation = "execute entry_by_id(abs(-1))";
        _ = await reader.ExecuteSqlAsync("prepare entry_by_id as select id from entries where id = ?", token);
        await Assert.That(async () => await ReadAsync(reader, invocation, token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync(GrantAbs, token);
        await Assert.That(async () => await ReadAsync(reader, invocation, token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        await Assert.That(await ReadAsync(reader, invocation, token)).IsEqualTo(1);
        _ = await reader.ExecuteSqlAsync("deallocate entry_by_id", token);
        await Assert.That(async () => await ReadAsync(reader, invocation, token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Checks that owner sessions retain trusted behavior and that cancellation stays distinguishable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OwnerAndCancelledSessionOperations()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        var owner = database.OpenSqlSession(DatabaseSqlSession.LocalOwner);
        var reader = database.OpenSqlSession(Reader);
        await Assert.That(owner.Principal).IsEqualTo(DatabaseSqlSession.LocalOwner);
        await Assert.That(await ReadAsync(owner, ReadEntries, token)).IsEqualTo(EntryCount);
        await Assert.That(async () => await ReadAsync(owner, "execute unknown_owner_statement", token)).Throws<InvalidOperationException>();
        _ = await owner.ExecuteSqlAsync("prepare owner_write as insert into entries values (?) returning id", token);
        await using var watch = owner.WatchQueryAsync(ReadEntries, token).GetAsyncEnumerator(token);
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var next = watch.MoveNextAsync().AsTask();
        var returned = await owner.ExecuteReturningAsync("execute owner_write(3)", token);
        await Assert.That(returned.Count).IsEqualTo(1);
        await Assert.That(await next).IsTrue();
        await Assert.That(watch.Current.Count).IsEqualTo(EntryCount + 1);
        await Assert.That(async () => await owner.ExecuteSqlAsync("insert into absent_table values (1)", token)).Throws<KeyNotFoundException>();
        var cancelled = new CancellationToken(true);
        await Assert.That(async () => await ReadAsync(reader, ReadEntries, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(async () => await reader.ExecuteSqlAsync(GrantEntries, cancelled)).Throws<OperationCanceledException>();
    }

    /// <summary>Readers and waiting watches propagate cancellation without replacing it with an access denial.</summary>
    /// <param name="trusted">Whether the session uses the local owner identity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationDuringDeliveryRemainsCancellation(bool trusted)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var database = await CreateAsync(timeout.Token);
        _ = await database.ExecuteSqlAsync(GrantEntries, timeout.Token);
        var session = database.OpenSqlSession(trusted ? DatabaseSqlSession.LocalOwner : Reader);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        await using var cursor = session.QuerySql(ReadEntries, stop.Token).GetAsyncEnumerator(stop.Token);
        await using var watch = session.WatchQueryAsync(ReadEntries, stop.Token).GetAsyncEnumerator(stop.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(await watch.MoveNextAsync()).IsTrue();
        var waiting = watch.MoveNextAsync().AsTask();
        await stop.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(async () => await waiting).Throws<OperationCanceledException>();
    }

    /// <summary>Honors an enumerator token with or without a separate statement token.</summary>
    /// <param name="statementCanCancel">Whether a statement deadline also applies.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EnumeratorCancellationClosesTheReader(bool statementCanCancel)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var database = await CreateAsync(timeout.Token);
        _ = await database.ExecuteSqlAsync(GrantEntries, timeout.Token);
        var reader = database.OpenSqlSession(Reader);
        using var stop = new CancellationTokenSource(Deadline);
        var token = statementCanCancel ? timeout.Token : CancellationToken.None;
        await using var cursor = reader.QuerySql(ReadEntries, token).GetAsyncEnumerator(stop.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await stop.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(await cursor.MoveNextAsync()).IsFalse();
    }

    /// <summary>Closing partially consumed streams with separate cancellation tokens leaves the session usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadersCanStopEarlyWithSeparateCancellationTokens()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        var reader = database.OpenSqlSession(Reader);
        using var consumer = new CancellationTokenSource(Deadline);
        await using (var cursor = reader.QuerySql(ReadEntries, token).GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        await using (var watch = reader.WatchQueryAsync(ReadEntries, token).GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await watch.MoveNextAsync()).IsTrue();
        }

        await Assert.That(await ReadAsync(reader, ReadEntries, token)).IsEqualTo(EntryCount);
    }

    /// <summary>Guards sequence operations independently of function and table grants.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GrantExecuteCannotEnableSequenceMutation()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create sequence serial_number", token);
        _ = await database.ExecuteSqlAsync("create table deliveries (id integer primary key)", token);
        _ = await database.ExecuteSqlAsync("grant insert on table deliveries to reader", token);
        _ = await database.ExecuteSqlAsync("grant execute on function nextval to reader", token);
        var reader = database.OpenSqlSession(Reader);
        await Assert.That(async () => await reader.ExecuteSqlAsync("insert into deliveries values (nextval('serial_number'))", token))
            .Throws<UnauthorizedAccessException>();
        var next = await database.ExecuteReturningAsync("select nextval('serial_number') as id", token);
        await Assert.That(next.Count).IsEqualTo(1);
        await Assert.That(next[0]["id"]).IsEqualTo(1L);
    }

    /// <summary>Prevents a restricted session from reading temporary objects that belong to its host.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporaryObjectsArePrivate()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create temp table temporary_entries (id integer)", token);
        _ = await database.ExecuteSqlAsync("create temp macro temporary_value(x) as x + 1", token);
        var reader = database.OpenSqlSession(Reader);
        await Assert.That(async () => await ReadAsync(reader, "select * from temp.temporary_entries", token)).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await ReadAsync(reader, "select temp.temporary_value(1)", token)).Throws<UnauthorizedAccessException>();
        await using var watch = reader.WatchQueryAsync("select * from missing_source", token).GetAsyncEnumerator(token);
        await Assert.That(async () => await watch.MoveNextAsync()).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Checks that a row conversion failure cannot expose the offending value to a restricted caller.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestrictedRowErrorsHaveNoValueDetails()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create table conversion_inputs (payload varchar)", token);
        _ = await database.ExecuteSqlAsync("insert into conversion_inputs values ('sensitive row value')", token);
        _ = await database.ExecuteSqlAsync("grant select on table conversion_inputs to reader", token);
        var reader = database.OpenSqlSession(Reader);
        const string query = "select cast(payload as bigint) from conversion_inputs";
        await Assert.That(async () => await ReadAsync(reader, query, token))
            .Throws<UnauthorizedAccessException>().WithMessage(SqlSecurityCatalog.Denied().Message);
    }

    /// <summary>Definer authorization permits the stored projection and keeps the source private.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefinerViewAndReplacement()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        const string published = "select * from published";
        _ = await database.ExecuteSqlAsync("create view published sql security definer as select id from entries", token);
        _ = await database.ExecuteSqlAsync(GrantPublished, token);
        var session = database.OpenSqlSession(Reader);
        await Assert.That(await ReadAsync(session, published, token)).IsEqualTo(EntryCount);
        await Assert.That(async () => await ReadAsync(session, ReadEntries, token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync("create or replace view published sql security definer as select id from entries", token);
        await Assert.That(async () => await ReadAsync(session, published, token)).Throws<UnauthorizedAccessException>();

        _ = await database.ExecuteSqlAsync(GrantPublished, token);
        _ = await database.WriteAsync(
            static (transaction, _) =>
            {
                transaction.Drop("entries");
                return ValueTask.CompletedTask;
            },
            token);
        await Assert.That(async () => await ReadAsync(session, published, token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Checks that renaming a definer view preserves grants while dropping one removes them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefinerViewGrantsFollowRenameButNotRecreation()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        const string create = "create view published sql security definer as select id from entries";
        const string renamed = "select * from renamed_view";
        _ = await database.ExecuteSqlAsync(create, token);
        _ = await database.ExecuteSqlAsync(GrantPublished, token);
        _ = await database.ExecuteSqlAsync("alter view published rename to renamed_view", token);
        var reader = database.OpenSqlSession(Reader);
        await Assert.That(await ReadAsync(reader, renamed, token)).IsEqualTo(EntryCount);

        _ = await database.ExecuteSqlAsync("drop view renamed_view", token);
        _ = await database.ExecuteSqlAsync("create view renamed_view sql security definer as select id from entries", token);
        await Assert.That(async () => await ReadAsync(reader, renamed, token)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Checks every query_table source before delivering the first row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QueryTableChecksLastSourceBeforeDelivery()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create table tail (id integer)", token);
        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        _ = await database.ExecuteSqlAsync("grant select on table tail to reader", token);
        var session = database.OpenSqlSession(Reader);
        const string query = "select * from query_table(['entries','tail'])";
        await Assert.That(await ReadAsync(session, query, token)).IsEqualTo(EntryCount);
        _ = await database.ExecuteSqlAsync("revoke select on table tail from reader", token);
        await using var cursor = session.QuerySql(query, token).GetAsyncEnumerator(token);
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Checks connection and schema usage separately from relation visibility.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiresConnectAndSchemaUsage()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create role unconnected", token);
        await Assert.That(() => database.OpenSqlSession("unconnected")).Throws<UnauthorizedAccessException>();

        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        var reader = database.OpenSqlSession(Reader);
        const string tableMetadata = "select * from information_schema.tables where table_name = 'entries'";
        await Assert.That(await ReadAsync(reader, tableMetadata, token)).IsEqualTo(1);
        _ = await database.ExecuteSqlAsync("revoke usage on schema main from reader", token);
        await Assert.That(async () => await ReadAsync(reader, ReadEntries, token)).Throws<UnauthorizedAccessException>();
        await Assert.That(await ReadAsync(reader, tableMetadata, token)).IsEqualTo(0);
    }

    /// <summary>Checks authorization logging records outcomes without exposing row data through errors or logs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AuditRecordsAllowedAndDeniedAccess()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("set enable_logging=true", token);
        var reader = database.OpenSqlSession(Reader);
        await Assert.That(async () => await ReadAsync(reader, ReadEntries, token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        await Assert.That(await ReadAsync(reader, ReadEntries, token)).IsEqualTo(EntryCount);
        await Assert.That(async () => await ReadAsync(reader, "select * from reactivedb_logs()", token)).Throws<UnauthorizedAccessException>();

        var rows = await database.Current.QuerySql("select message from reactivedb_logs() where component = 'security'", token).ToArrayAsync(token);
        var log = new System.Text.StringBuilder();
        foreach (var row in rows)
        {
            _ = log.AppendLine((string)row["message"]!);
        }

        var messages = log.ToString();
        await Assert.That(messages).Contains("result=allowed");
        await Assert.That(messages).Contains("result=denied");
        await Assert.That(messages).DoesNotContain(ReadEntries);
    }

    /// <summary>Checks that a returning projection and conflict update require their own rights.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReturningAndConflictRequireSeparatePrivileges()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        var reader = database.OpenSqlSession(Reader);
        const string returning = "insert into entries values (3) returning id";
        const string conflict = "insert into entries values (1) on conflict (id) do update set id = excluded.id";

        _ = await database.ExecuteSqlAsync("grant insert on table entries to reader", token);
        await Assert.That(async () => await reader.ExecuteReturningAsync(returning, token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        await Assert.That((await reader.ExecuteReturningAsync(returning, token)).Count).IsEqualTo(1);
        await Assert.That(async () => await reader.ExecuteSqlAsync(conflict, token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync("grant update on table entries to reader", token);
        await Assert.That(await reader.ExecuteSqlAsync(conflict, token)).IsEqualTo(1);
    }

    /// <summary>Checks that SQL COPY intersects the host file grant with role privileges.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CopyRequiresDestinationGrant() => SqlCatalogTestHelpers.WithPathAsync(async path =>
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        database.FileTransferRoot = Path.GetDirectoryName(path);
        var reader = database.OpenSqlSession(Reader);
        const string copy = "copy entries to 'entries.csv' (format csv)";

        _ = await database.ExecuteSqlAsync(GrantEntries, token);
        await Assert.That(async () => await reader.ExecuteSqlAsync(copy, token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync("grant use on destination \"entries.csv\" to reader", token);
        await Assert.That(await reader.ExecuteSqlAsync(copy, token)).IsEqualTo(EntryCount);
        _ = await database.ExecuteSqlAsync("grant use on destination \"../outside.csv\" to reader", token);
        await Assert.That(async () => await reader.ExecuteSqlAsync("copy entries to '../outside.csv' (format csv)", token))
            .Throws<UnauthorizedAccessException>().WithMessage(SqlSecurityCatalog.Denied().Message);
    });

    /// <summary>Checks input privileges before opening COPY sources and rejects wildcard access.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CopyFromRequiresInsertAndLiteralDestination() => SqlCatalogTestHelpers.WithPathAsync(async path =>
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        database.FileTransferRoot = Path.GetDirectoryName(path);
        _ = await database.ExecuteSqlAsync("create table imports (id integer primary key)", token);
        _ = await database.ExecuteSqlAsync("copy entries to 'source.csv' (format csv)", token);
        _ = await database.ExecuteSqlAsync("grant use on destination \"source.csv\" to reader", token);
        var reader = database.OpenSqlSession(Reader);
        const string copy = "copy imports from 'source.csv' (format csv)";

        await Assert.That(async () => await reader.ExecuteSqlAsync(copy, token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync("grant insert on table imports to reader", token);
        await Assert.That(async () => await reader.ExecuteSqlAsync("copy imports from '*.csv' (format csv)", token))
            .Throws<UnauthorizedAccessException>();
        await Assert.That(await reader.ExecuteSqlAsync(copy, token)).IsEqualTo(EntryCount);
        await Assert.That(async () => await ReadAsync(reader, "select * from imports", token)).Throws<UnauthorizedAccessException>();
    });

    /// <summary>Checks metadata omits ungranted objects and stored macro definitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MetadataFollowsSchemaObjectAndFunctionGrants()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create schema private_schema", token);
        _ = await database.ExecuteSqlAsync("create macro private_schema.hidden_macro(x) as x + 1", token);
        _ = await database.ExecuteSqlAsync("create macro visible_macro(x) as x + 2", token);
        _ = await database.ExecuteSqlAsync("grant execute on macro private_schema.hidden_macro to reader", token);
        _ = await database.ExecuteSqlAsync(GrantAbs, token);
        var reader = database.OpenSqlSession(Reader);
        const string schemas = "select * from information_schema.schemata where schema_name = 'private_schema'";
        const string macros = "select * from information_schema.reactivedb_functions where function_name in ('hidden_macro', 'visible_macro')";
        await Assert.That(await ReadAsync(reader, schemas, token)).IsEqualTo(0);
        await Assert.That(await ReadAsync(reader, macros, token)).IsEqualTo(0);

        _ = await database.ExecuteSqlAsync("grant usage on schema private_schema to reader", token);
        await Assert.That(await ReadAsync(reader, schemas, token)).IsEqualTo(1);
        await Assert.That(await ReadAsync(reader, macros, token)).IsEqualTo(1);
    }

    /// <summary>Checks literal updates and execution of generated expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralUpdatesAndGeneratedFunctions()
    {
        using var timeout = new CancellationTokenSource(Deadline);
        var token = timeout.Token;
        var database = await CreateAsync(token);
        _ = await database.ExecuteSqlAsync("create table writable (qty integer)", token);
        _ = await database.ExecuteSqlAsync("insert into writable values (1)", token);
        _ = await database.ExecuteSqlAsync("grant update on table writable to reader", token);
        var reader = database.OpenSqlSession(Reader);
        await Assert.That(await reader.ExecuteSqlAsync("update writable set qty = 7", token)).IsEqualTo(1);
        _ = await database.ExecuteSqlAsync("create table calculated (raw integer, value integer generated always as (abs(raw)) virtual)", token);
        _ = await database.ExecuteSqlAsync("grant insert on table calculated to reader", token);
        const string insert = "insert into calculated (raw) values (-1)";
        await Assert.That(async () => await reader.ExecuteSqlAsync(insert, token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync(GrantAbs, token);
        await Assert.That(await reader.ExecuteSqlAsync(insert, token)).IsEqualTo(1);
    }

    /// <summary>Creates a small catalog with a role that can connect.</summary>
    /// <param name="token">Cancellation.</param>
    /// <returns>Seeded database.</returns>
    private static async Task<Database> CreateAsync(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("create table entries (id integer primary key)", token);
        _ = await database.ExecuteSqlAsync("insert into entries values (1), (2)", token);
        _ = await database.ExecuteSqlAsync("create view indirect as select * from entries", token);
        _ = await database.ExecuteSqlAsync("create view outer_view as select * from indirect", token);
        _ = await database.ExecuteSqlAsync("create role reader", token);
        _ = await database.ExecuteSqlAsync("grant connect on database reactivedb to reader", token);
        _ = await database.ExecuteSqlAsync("grant usage on schema main to reader", token);
        return database;
    }

    /// <summary>Counts rows without inspecting protected fields.</summary>
    /// <param name="session">Restricted handle.</param>
    /// <param name="query">Query text.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Row count.</returns>
    private static async Task<int> ReadAsync(DatabaseSqlSession session, string query, CancellationToken token)
    {
        var count = 0;
        await foreach (var row in session.QuerySql(query, token))
        {
            _ = row;
            count++;
        }

        return count;
    }
}

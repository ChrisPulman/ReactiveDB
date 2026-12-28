// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks private temporary catalogs on authenticated SQL handles.</summary>
public sealed class SqlRoleTemporarySessionTests
{
    /// <summary>Creates the role-local table.</summary>
    private const string CreateScratch = "CREATE TEMP TABLE scratch (id BIGINT)";

    /// <summary>Reads the role-local table.</summary>
    private const string ReadScratch = "SELECT * FROM scratch";

    /// <summary>Creates the durable shared table.</summary>
    private const string CreateShared = "CREATE TABLE shared_items (id BIGINT)";

    /// <summary>Reads the durable shared table.</summary>
    private const string ReadShared = "SELECT * FROM shared_items";

    /// <summary>Expected macro result.</summary>
    private const long MacroValue = 2L;

    /// <summary>Value belonging to the second session.</summary>
    private const long SecondValue = 9L;

    /// <summary>Value published to the file.</summary>
    private const long FileValue = 7L;

    /// <summary>Even a captured host snapshot cannot authorize private relations or macros.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task HostCatalogChecksTemporaryPrivileges()
    {
        var database = new Database();
        await SqlCatalogTestHelpers.SetupAsync(database, "CREATE TEMP TABLE local_only (id BIGINT); CREATE TEMP MACRO local_fn(x) AS x + 1");
        var snapshot = database.Current;
        var permissions = new SqlPermissionContext("restricted", snapshot, snapshot.SearchPath);
        const string key = $"{SqlSchemaNames.TemporaryPrefix}local_only";
        await Assert.That(() => permissions.Relation(key, snapshot.Tables[key], SqlPrivilege.Select)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => permissions.Macro(snapshot.Definitions.TemporaryMacros["local_fn"], snapshot.Definitions.Macros)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Owner handles keep temporary tables, views, macros and prepared statements private.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OwnerCatalogsArePrivate()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TEMP TABLE host_only (id BIGINT)", token);
        var first = database.OpenSqlSession(DatabaseSqlSession.LocalOwner);
        var second = database.OpenSqlSession(DatabaseSqlSession.LocalOwner);
        await Assert.That(async () => await first.QuerySql("SELECT * FROM host_only", token).ToArrayAsync()).Throws<KeyNotFoundException>();
        _ = await first.ExecuteSqlAsync(CreateScratch, token);
        _ = await first.ExecuteSqlAsync("CREATE TEMP VIEW scratch_view AS SELECT id FROM scratch", token);
        _ = await first.ExecuteSqlAsync("CREATE TEMP MACRO scratch_value(x) AS x + 1", token);
        _ = await first.ExecuteSqlAsync("PREPARE write_scratch AS INSERT INTO scratch VALUES (?) RETURNING id", token);
        var version = database.Current.Version;
        var returned = await first.ExecuteReturningAsync("EXECUTE write_scratch(1)", token);
        await Assert.That(returned[0]["id"]).IsEqualTo(1L);
        await Assert.That(database.Current.Version).IsEqualTo(version);
        _ = await first.ExecuteSqlAsync("PREPARE read_scratch AS SELECT scratch_value(id) AS n FROM scratch_view", token);
        await Assert.That((await first.QuerySql("EXECUTE read_scratch", token).SingleAsync())["n"]).IsEqualTo(MacroValue);
        await Assert.That(async () => await second.QuerySql(ReadScratch, token).ToArrayAsync()).Throws<KeyNotFoundException>();
        await Assert.That(async () => await second.QuerySql("EXECUTE read_scratch", token).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(async () => await database.Current.QuerySql(ReadScratch, token).ToArrayAsync()).Throws<KeyNotFoundException>();
        _ = await second.ExecuteSqlAsync(CreateScratch, token);
        _ = await second.ExecuteSqlAsync("INSERT INTO scratch VALUES (9)", token);
        await Assert.That((await first.QuerySql("SELECT id FROM scratch", token).SingleAsync())["id"]).IsEqualTo(1L);
        await Assert.That((await second.QuerySql("SELECT id FROM scratch", token).SingleAsync())["id"]).IsEqualTo(SecondValue);
        _ = await first.ExecuteSqlAsync(CreateShared, token);
        await Assert.That(await second.QuerySql(ReadShared, token).CountAsync()).IsEqualTo(0);
        await Assert.That(await database.Current.QuerySql("SELECT * FROM host_only", token).CountAsync()).IsEqualTo(0);
    }

    /// <summary>Restricted handles retain authorization while owner temporary objects remain unavailable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RestrictedCatalogRemainsAuthorized()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE ROLE reader", token);
        _ = await database.ExecuteSqlAsync("GRANT CONNECT ON DATABASE reactivedb TO reader", token);
        _ = await database.ExecuteSqlAsync("GRANT USAGE ON SCHEMA main TO reader", token);
        _ = await database.ExecuteSqlAsync(CreateShared, token);
        _ = await database.ExecuteSqlAsync("GRANT SELECT ON TABLE shared_items TO reader", token);
        var owner = database.OpenSqlSession(DatabaseSqlSession.LocalOwner);
        var reader = database.OpenSqlSession("reader");
        _ = await owner.ExecuteSqlAsync("CREATE TEMP TABLE private_items (id BIGINT)", token);
        _ = await owner.ExecuteSqlAsync("INSERT INTO shared_items VALUES (1)", token);
        await Assert.That(await reader.QuerySql(ReadShared, token).CountAsync()).IsEqualTo(1);
        await Assert.That(async () => await reader.QuerySql("SELECT * FROM private_items", token).ToArrayAsync()).Throws<UnauthorizedAccessException>();
        await Assert.That(async () => await reader.ExecuteSqlAsync("CREATE TEMP TABLE denied (id BIGINT)", token)).Throws<UnauthorizedAccessException>();
        _ = await database.ExecuteSqlAsync("REVOKE SELECT ON TABLE shared_items FROM reader", token);
        await Assert.That(async () => await reader.QuerySql(ReadShared, token).ToArrayAsync()).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Authenticated file sessions publish durable tables while temporary objects remain private.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FileCatalogsRemainPrivate() => SqlCatalogTestHelpers.WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            var first = file.OpenSqlSession(DatabaseSqlSession.LocalOwner);
            var second = file.OpenSqlSession(DatabaseSqlSession.LocalOwner);
            _ = await first.ExecuteSqlAsync(CreateScratch, token);
            _ = await first.ExecuteSqlAsync("INSERT INTO scratch VALUES (1)", token);
            _ = await first.ExecuteSqlAsync(CreateShared, token);
            _ = await first.ExecuteSqlAsync("INSERT INTO shared_items VALUES (7)", token);
            await Assert.That((await second.QuerySql("SELECT id FROM shared_items", token).SingleAsync())["id"]).IsEqualTo(FileValue);
            await Assert.That(async () => await second.QuerySql(ReadScratch, token).ToArrayAsync()).Throws<KeyNotFoundException>();
            await Assert.That(async () => await file.Current.QuerySql(ReadScratch, token).ToArrayAsync()).Throws<KeyNotFoundException>();
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        var owner = reopened.OpenSqlSession(DatabaseSqlSession.LocalOwner);
        await Assert.That((await owner.QuerySql("SELECT id FROM shared_items", token).SingleAsync())["id"]).IsEqualTo(FileValue);
        await Assert.That(async () => await owner.QuerySql(ReadScratch, token).ToArrayAsync()).Throws<KeyNotFoundException>();
    });
}

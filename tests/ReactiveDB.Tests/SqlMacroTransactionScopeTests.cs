// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies temporary macro scope and transactional visibility.</summary>
public sealed class SqlMacroTransactionScopeTests
{
    /// <summary>Invocation shared by the macro fixtures.</summary>
    private const string Query = "SELECT scoped(2)";

    /// <summary>Temporary macro adding one to its argument.</summary>
    private const string TemporaryMacro = "CREATE TEMP MACRO scoped(x) AS x + 1";

    /// <summary>Temporary macro multiplying its argument by ten.</summary>
    private const string OtherTemporaryMacro = "CREATE TEMP MACRO scoped(x) AS x * 10";

    /// <summary>Persistent macro adding one hundred to its argument.</summary>
    private const string PersistentMacro = "CREATE MACRO scoped(x) AS x + 100";

    /// <summary>Rolls back creation of a temporary macro.</summary>
    private const string RolledBackCreation = "BEGIN; CREATE TEMP MACRO scoped(x) AS x + 1; ROLLBACK";

    /// <summary>Rolls back a temporary macro replacement to a savepoint.</summary>
    private const string RolledBackReplacement = "BEGIN; SAVEPOINT original; DROP MACRO scoped; CREATE TEMP MACRO scoped(x) AS x * 10; ROLLBACK TO original; RELEASE original; COMMIT";

    /// <summary>Drops the visible macro.</summary>
    private const string DropMacro = "DROP MACRO scoped";

    /// <summary>Committed temporary definitions are visible only in subsequent snapshots of their database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CreationIsScopedToDatabaseAndSnapshot()
    {
        var first = new Database();
        var second = new Database();
        var before = first.Current;
        await SetupAsync(first, TemporaryMacro);

        await Assert.That(await ReadAsync(first.Current, Query)).IsEqualTo("3");
        _ = await Assert.That(async () => await ReadAsync(before, Query)).Throws<Exception>();
        _ = await Assert.That(async () => await ReadAsync(second.Current, Query)).Throws<Exception>();
    }

    /// <summary>Transaction and savepoint rollback discard temporary changes while retaining earlier definitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RollbackRestoresTemporaryDefinitions()
    {
        var database = new Database();
        await SetupAsync(database, RolledBackCreation);
        _ = await Assert.That(async () => await ReadAsync(database.Current, Query)).Throws<Exception>();

        await SetupAsync(database, TemporaryMacro);
        await SetupAsync(database, RolledBackReplacement);
        await Assert.That(await ReadAsync(database.Current, Query)).IsEqualTo("3");
    }

    /// <summary>Independent databases can concurrently create and invoke different temporary macros with the same name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentDatabasesDoNotShareTemporaryMacros()
    {
        var first = new Database();
        var second = new Database();
        await Task.WhenAll(SetupAsync(first, TemporaryMacro), SetupAsync(second, OtherTemporaryMacro));
        var results = await Task.WhenAll(ReadAsync(first.Current, Query), ReadAsync(second.Current, Query));

        await Assert.That(results[0]).IsEqualTo("3");
        await Assert.That(results[1]).IsEqualTo("20");
    }

    /// <summary>Dropping a temporary shadow reveals the persistent macro without changing older snapshots.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DroppingShadowRestoresPersistentMacro()
    {
        var database = new Database();
        await SetupAsync(database, PersistentMacro);
        var persistent = database.Current;
        await SetupAsync(database, TemporaryMacro);
        var shadowed = database.Current;
        await Assert.That(await ReadAsync(shadowed, Query)).IsEqualTo("3");

        await SetupAsync(database, DropMacro);
        await Assert.That(await ReadAsync(database.Current, Query)).IsEqualTo("102");
        await Assert.That(await ReadAsync(persistent, Query)).IsEqualTo("102");
        await Assert.That(await ReadAsync(shadowed, Query)).IsEqualTo("3");
    }

    /// <summary>Prepared calls use the executing snapshot's macro scope.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedCallResolvesCurrentScope()
    {
        const string execute = "EXECUTE call_scoped(2)";
        var db = new Database();
        await SetupAsync(db, "CREATE MACRO scoped(x INTEGER) AS x + 100; PREPARE call_scoped AS SELECT scoped(?)");
        var before = db.Current;
        await RunAsync(db, TemporaryMacro);
        var shadowed = db.Current;
        await RunAsync(db, "DROP MACRO scoped");
        await Assert.That(await ReadAsync(before, execute)).IsEqualTo("102");
        await Assert.That(await ReadAsync(shadowed, execute)).IsEqualTo("3");
        await Assert.That(await ReadAsync(db.Current, execute)).IsEqualTo("102");
    }
}

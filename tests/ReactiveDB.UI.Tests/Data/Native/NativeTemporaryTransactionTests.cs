// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Transactions of an editor change its own temporary tables, whatever schema it has selected.</summary>
public sealed class NativeTemporaryTransactionTests
{
    /// <summary>Two schemas and a temporary table with one row.</summary>
    private const string Setup =
        "CREATE SCHEMA k; CREATE TABLE u (i INTEGER); INSERT INTO u VALUES (100); USE k; CREATE TABLE u (i INTEGER); CREATE TEMP TABLE scratch (i INTEGER); INSERT INTO scratch VALUES (7)";

    /// <summary>Reads the temporary table.</summary>
    private const string Read = "SELECT i FROM scratch ORDER BY i";

    /// <summary>Lists what another editor can see.</summary>
    private const string Listing = "SELECT count(*) AS n FROM information_schema.tables WHERE table_name LIKE 'scratch%' OR table_name LIKE 'other%'";

    /// <summary>Name of the attached database.</summary>
    private const string Alias = "side";

    /// <summary>Scripts with and without savepoints use temporary tables after a schema was selected.</summary>
    /// <param name="sql">Script that runs after USE.</param>
    /// <param name="expected">Outcome of its statements.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BEGIN; INSERT INTO scratch SELECT 8; INSERT INTO u SELECT i FROM scratch; COMMIT; SELECT i FROM k.u ORDER BY i", "affected 0 / affected 1 / affected 2 / affected 0 / 7;8")]
    [Arguments("BEGIN; CREATE TEMP TABLE other (i INTEGER); INSERT INTO other VALUES (1); COMMIT; SELECT i FROM other", "affected 0 / affected 0 / affected 1 / affected 0 / 1")]
    [Arguments("BEGIN; CREATE TEMP TABLE other (i INTEGER); ROLLBACK; SELECT i FROM scratch ORDER BY i", "affected 0 / affected 0 / affected 0 / 7")]
    [Arguments(
        "BEGIN; INSERT INTO scratch VALUES (8); SAVEPOINT p; DELETE FROM scratch; ROLLBACK TO p; INSERT INTO u SELECT i FROM scratch; COMMIT; SELECT i FROM scratch ORDER BY i",
        "affected 3 / 7;8")]
    [Arguments(
        "BEGIN; INSERT INTO scratch VALUES (8); SAVEPOINT \"a b\"; SAVEPOINT q; DELETE FROM scratch; ROLLBACK TO SAVEPOINT q; RELEASE SAVEPOINT Q; RELEASE \"a b\"; COMMIT; SELECT i FROM scratch",
        "affected 1 / 7;8")]
    [Arguments("BEGIN; SAVEPOINT p; DELETE FROM scratch; ROLLBACK; SELECT i FROM scratch ORDER BY i", "affected 0 / 7")]
    [Arguments("BEGIN; SAVEPOINT p; INSERT INTO reactivedb.u VALUES (101); COMMIT; SELECT i FROM main.u ORDER BY i", "affected 1 / 100;101")]
    public async Task TransactionsUseTemporaryTables(string sql, string expected)
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        await using var other = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, Setup);
        await Assert.That(await ScriptReader.RunAsync(channel, sql)).IsEqualTo(expected);
        await Assert.That(await ScriptReader.RunAsync(other, Listing)).IsEqualTo("0");
    }

    /// <summary>A batch that fails changes neither temporary nor stored tables, and the editor goes on.</summary>
    /// <param name="end">Statements after the first change.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO missing VALUES (1)")]
    [Arguments("ROLLBACK TO unknown")]
    [Arguments("INSERT INTO u VALUES ('x')")]
    public async Task FailedBatchIsUndone(string end)
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, Setup);
        await Assert.That(() => ScriptReader.RunAsync(channel, $"BEGIN; SAVEPOINT p; INSERT INTO scratch VALUES (8); INSERT INTO u VALUES (1); {end}; COMMIT")).Throws<Exception>();
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await ScriptReader.RunAsync(channel, $"{Read}; SELECT count(*) AS n FROM u; BEGIN; INSERT INTO u VALUES (2); COMMIT"))
            .IsEqualTo("7 / 0 / affected 0 / affected 1 / affected 0");
    }

    /// <summary>A transaction that lost against another writer is undone, so the editor can start again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LostCommitDoesNotBlockTheEditor()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, "CREATE TABLE u (i INTEGER); BEGIN; INSERT INTO u VALUES (1)");
        _ = await session.Store.CommitAsync(static async (staged, token) => _ = await staged.ExecuteSqlAsync("INSERT INTO u VALUES (5)", token), CancellationToken.None);
        await Assert.That(() => ScriptReader.RunAsync(channel, "COMMIT")).Throws<InvalidOperationException>().WithMessageContaining("conflict");
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await ScriptReader.RunAsync(channel, "INSERT INTO u VALUES (6); BEGIN; INSERT INTO u VALUES (7); COMMIT; SELECT i FROM u ORDER BY i"))
            .IsEqualTo("affected 1 / affected 0 / affected 1 / affected 0 / 5;6;7");
    }

    /// <summary>A transaction on an attached database refuses the temporary tables that it cannot see.</summary>
    /// <param name="statement">Statement that uses a temporary object.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO t SELECT i FROM scratch")]
    [Arguments("INSERT INTO t SELECT i FROM temp.scratch")]
    [Arguments("CREATE TEMP TABLE leaked (i INTEGER)")]
    [Arguments("CREATE OR REPLACE TEMPORARY TABLE leaked (i INTEGER)")]
    public async Task AttachedDatabaseRefusesTemporaryTables(string statement)
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.AttachAsync(Alias, ":memory:", false, CancellationToken.None);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, $"USE {Alias}; CREATE TABLE t (temp INTEGER); CREATE TEMP TABLE scratch (i INTEGER); INSERT INTO scratch VALUES (7)");
        await Assert.That(() => ScriptReader.RunAsync(channel, $"BEGIN; {statement}; COMMIT")).Throws<InvalidOperationException>().WithMessageContaining("temporary tables");
        await Assert.That(() => ScriptReader.RunAsync(channel, $"BEGIN; SAVEPOINT p; {statement}; COMMIT")).Throws<InvalidOperationException>().WithMessageContaining("temporary tables");
        const string allowed =
            """
            BEGIN; INSERT INTO t (temp) VALUES (1); COMMIT;
            BEGIN; SAVEPOINT p; UPDATE t SET temp = 2; COMMIT;
            SELECT temp FROM t; INSERT INTO t SELECT i FROM scratch
            """;
        await Assert.That(await ScriptReader.RunAsync(channel, allowed))
            .IsEqualTo("affected 0 / affected 1 / affected 0 / affected 1 / 2 / affected 1");
    }
}

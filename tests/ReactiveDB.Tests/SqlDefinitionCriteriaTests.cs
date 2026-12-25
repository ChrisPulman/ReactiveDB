// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks the DDL acceptance criteria that depend on catalog state, attachments or recovery.</summary>
public sealed class SqlDefinitionCriteriaTests
{
    /// <summary>Attachment alias.</summary>
    private const string Alias = "other";

    /// <summary>Repeats the only complete composite key.</summary>
    private const string DuplicatePair = "INSERT INTO u VALUES (1,2)";

    /// <summary>Expands a macro through each snapshot.</summary>
    private const string Pick = "SELECT pick(2)";

    /// <summary>DDL-02 copies neither a default nor a nullability constraint.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CopiedTableHasNoDefault()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE source (i INTEGER DEFAULT 9 NOT NULL); CREATE TABLE copy AS SELECT * FROM source LIMIT 0; INSERT INTO copy DEFAULT VALUES; "
        + "INSERT INTO source DEFAULT VALUES");
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT i FROM copy")).IsEqualTo("NULL");
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT i FROM source")).IsEqualTo("9");
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO source VALUES (NULL)", CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>DDL-05 enforces a rebuilt composite index after journal replay and after a checkpoint.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RebuiltCompositeIndexSurvivesReopen() => WithPathAsync(static async path =>
    {
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await file.ExecuteBatchAsync("CREATE TABLE u (a INTEGER, b INTEGER); CREATE UNIQUE INDEX ab ON u(a,b)", CancellationToken.None);
            await RejectsPairAsync(file, "INSERT INTO u VALUES (1,2),(1,2)", "0");
            _ = await file.ExecuteSqlAsync("INSERT INTO u VALUES (NULL,2),(NULL,2),(1,2)", CancellationToken.None);
            _ = await file.ExecuteBatchAsync("DROP INDEX ab; CREATE UNIQUE INDEX ab ON u(a,b)", CancellationToken.None);
            await RejectsPairAsync(file, DuplicatePair, "3");
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            await RejectsPairAsync(replayed, DuplicatePair, "3");
            await replayed.CheckpointAsync(CancellationToken.None);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await RejectsPairAsync(restored, DuplicatePair, "3");
    });

    /// <summary>DDL-06 accepts the same child after its missing parent is added.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ChildSucceedsAfterParent()
    {
        const string child = "INSERT INTO c VALUES (3)";
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE p (id INTEGER PRIMARY KEY); CREATE TABLE c (pid INTEGER REFERENCES p(id))");
        await Assert.That(async () => await database.ExecuteSqlAsync(child, CancellationToken.None)).Throws<InvalidOperationException>();
        _ = await database.ExecuteSqlAsync("INSERT INTO p VALUES (3)", CancellationToken.None);
        await Assert.That(await database.ExecuteSqlAsync(child, CancellationToken.None)).IsEqualTo(1L);
        await Assert.That(async () => await database.ExecuteSqlAsync("DELETE FROM p", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT p.id, c.pid FROM p JOIN c ON p.id = c.pid")).IsEqualTo("3|3");
    }

    /// <summary>DDL-07 keeps the type and every value when one conversion fails.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FailedConversionKeepsColumn()
    {
        const string alter = "ALTER TABLE a ALTER COLUMN s TYPE INTEGER USING CAST(s AS INTEGER)";
        const string type = "SELECT data_type FROM information_schema.columns WHERE table_name = 'a'";
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE a (s VARCHAR); INSERT INTO a VALUES ('12'),('bad')");
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync(alter, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, type)).IsEqualTo("VARCHAR");
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT s FROM a ORDER BY s")).IsEqualTo("12;bad");
        _ = await database.ExecuteSqlAsync("DELETE FROM a WHERE s = 'bad'", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(alter, CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, type)).IsEqualTo("INTEGER");
    }

    /// <summary>DDL-11 wraps at the declared maximum and rejects a zero increment.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BoundedSequenceWraps()
    {
        const string next = "SELECT nextval('s') AS v";
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SEQUENCE s START 2 MINVALUE 1 MAXVALUE 2 CYCLE", CancellationToken.None);
        await Assert.That(SqlCriterionRows.Format(await database.ExecuteReturningAsync(next, CancellationToken.None))).IsEqualTo("2");
        await Assert.That(SqlCriterionRows.Format(await database.ExecuteReturningAsync(next, CancellationToken.None))).IsEqualTo("1");
        await Assert.That(async () => await database.ExecuteSqlAsync("CREATE SEQUENCE z INCREMENT 0", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>DDL-11 and DDL-14 reject writes through a read-only attachment without changing its state.</summary>
    /// <param name="sql">Rejected mutation.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT nextval('s') AS v")]
    [Arguments("INSERT INTO t VALUES (8) RETURNING i")]
    public async Task ReadOnlyAttachmentKeepsState(string sql)
    {
        var attached = new Database();
        await SetupAsync(attached, "CREATE SEQUENCE s START 5; CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (7)");
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync(Alias, attached, true, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("USE other", CancellationToken.None);
        var before = attached.Current;
        await Assert.That(async () => await connection.ExecuteReturningAsync(sql, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(attached.Current).IsSameReferenceAs(before);
        await Assert.That(SqlCriterionRows.Format(await attached.ExecuteReturningAsync("SELECT nextval('s') AS v", CancellationToken.None))).IsEqualTo("5");
    }

    /// <summary>DDL-12a keeps each snapshot on the macro definition that it captured.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SnapshotsKeepMacroDefinitions()
    {
        var database = new Database();
        var absent = database.Current;
        _ = await database.ExecuteSqlAsync("CREATE MACRO pick(x) AS x", CancellationToken.None);
        var permanent = database.Current;
        _ = await database.ExecuteSqlAsync("CREATE TEMP MACRO pick(x) AS x * 10", CancellationToken.None);
        var temporary = database.Current;
        _ = await database.ExecuteSqlAsync("CREATE OR REPLACE TEMP MACRO pick(x) AS x * 100", CancellationToken.None);
        await Assert.That(async () => await SqlCriterionRows.ReadAsync(absent, Pick)).Throws<FormatException>();
        await Assert.That(await SqlCriterionRows.ReadAsync(permanent, Pick)).IsEqualTo("2");
        await Assert.That(await SqlCriterionRows.ReadAsync(temporary, Pick)).IsEqualTo("20");
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, Pick)).IsEqualTo("200");
    }

    /// <summary>DDL-14 publishes no alias for a corrupt file and leaves an existing attachment usable.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CorruptAttachmentLeavesOthersUsable() => WithPathAsync(static async path =>
    {
        const string corrupt = "corrupt.dbrx";
        var root = Path.GetDirectoryName(path)!;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await file.ExecuteBatchAsync("CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (7)", CancellationToken.None);
            await file.CheckpointAsync(CancellationToken.None);
        }

        await File.WriteAllTextAsync(Path.Combine(root, corrupt), "invalid checkpoint", CancellationToken.None);
        await using var connection = new DatabaseConnection(new Database(), root);
        await connection.AttachAsync(Alias, path, true, CancellationToken.None);
        await Assert.That(async () => await connection.ExecuteSqlAsync("CREATE TABLE other.z (i INTEGER)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await connection.AttachAsync("broken", Path.Combine(root, corrupt), true, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(1);
        var rows = await connection.QuerySql("SELECT i FROM other.t", CancellationToken.None).ToArrayAsync();
        await Assert.That(SqlCriterionRows.Format(rows)).IsEqualTo("7");
    });

    /// <summary>Rejects a repeated key and checks that no candidate row remains.</summary>
    /// <param name="file">Open file.</param>
    /// <param name="sql">Insert containing a duplicate.</param>
    /// <param name="count">Stored row count.</param>
    /// <returns>Completion.</returns>
    private static async Task RejectsPairAsync(DatabaseFile file, string sql, string count)
    {
        await Assert.That(async () => await file.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await SqlCriterionRows.ReadAsync(file.Current, "SELECT count(*) FROM u")).IsEqualTo(count);
    }
}

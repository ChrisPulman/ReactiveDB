// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks the boundary between owned objects, incoming references and independent sources.</summary>
public sealed class SqlDropDependencyTests
{
    /// <summary>Removing foreign keys retains child data, indexes, other constraints and default sequences.</summary>
    /// <param name="checkpoint">Whether to checkpoint after the drop.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CascadeDetachesOnlyIncomingKeys(bool checkpoint) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await file.ExecuteBatchAsync(
                """
                CREATE SEQUENCE ids;
                CREATE TABLE parent (id BIGINT PRIMARY KEY DEFAULT nextval('ids'), prev BIGINT REFERENCES parent(id));
                CREATE INDEX owned ON parent(prev);
                CREATE TABLE other (id BIGINT PRIMARY KEY);
                CREATE TABLE child (id BIGINT, a BIGINT REFERENCES parent(id), b BIGINT, c BIGINT REFERENCES other(id),
                    CONSTRAINT pk PRIMARY KEY (id), FOREIGN KEY (b) REFERENCES parent(id));
                CREATE UNIQUE INDEX retained ON child(a);
                INSERT INTO other VALUES (1);
                INSERT INTO parent DEFAULT VALUES;
                INSERT INTO child VALUES (1, 1, 1, 1);
                """, token);
            var before = file.Current;
            await Assert.That(async () => await file.ExecuteSqlAsync("DROP TABLE IF EXISTS parent RESTRICT", token)).Throws<InvalidOperationException>();
            await Assert.That(file.Current).IsSameReferenceAs(before);
            _ = await file.ExecuteSqlAsync("DROP TABLE PARENT CASCADE", token);
            await Assert.That(file.Current.Version).IsEqualTo(before.Version + 1);
            await Assert.That(await ReadAsync(before, "SELECT id FROM parent")).IsEqualTo("1");
            _ = await file.ExecuteSqlAsync("CREATE INDEX owned ON child(b)", token);
            if (checkpoint)
            {
                await file.CheckpointAsync(token);
            }
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(restored.Current, "SELECT a FROM child")).IsEqualTo("1");
        _ = await restored.ExecuteSqlAsync("INSERT INTO child VALUES (2, 2, 2, 1)", token);
        await Assert.That(async () => await restored.ExecuteSqlAsync("INSERT INTO child VALUES (3, 2, 3, 1)", token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await restored.ExecuteSqlAsync("INSERT INTO child VALUES (3, 3, 3, 2)", token)).Throws<InvalidOperationException>();
        await Assert.That(await restored.ExecuteSqlAsync("DROP SEQUENCE ids", token)).IsEqualTo(0L);
    });

    /// <summary>Roles and qualifiers distinguish unrelated definitions from a transitive macro dependency.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MacroClosureRespectsNamespaces()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteBatchAsync(
            """
            CREATE SCHEMA s;
            CREATE TABLE t (id INTEGER);
            CREATE TABLE s.t (id INTEGER);
            CREATE MACRO s.direct() AS TABLE SELECT * FROM s.t;
            CREATE TEMP MACRO indirect() AS TABLE SELECT * FROM s.direct();
            CREATE MACRO kept(x := 1) AS x + 1;
            CREATE VIEW unaffected AS SELECT 'FROM s.t' AS label, id FROM t;
            INSERT INTO t VALUES (1);
            """, token);
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP TABLE IF EXISTS s.t", token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("DROP TABLE s.t CASCADE", token);
        await Assert.That(db.Current.Definitions.TemporaryMacros.IsEmpty).IsTrue();
        await Assert.That(db.Current.Definitions.Macros.Count).IsEqualTo(1);
        await Assert.That(await ReadAsync(db.Current, "SELECT label FROM unaffected")).IsEqualTo("FROM s.t");
        await Assert.That(await ReadAsync(db.Current, "SELECT kept()")).IsEqualTo("2");
    }

    /// <summary>Shared sources and recursive macro calls are visited once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CyclesAndSharedSources()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteBatchAsync(
            """
            CREATE TABLE t (id INTEGER);
            CREATE VIEW v AS SELECT * FROM t;
            CREATE VIEW both_sources AS SELECT t.id FROM t JOIN v ON t.id = v.id;
            CREATE MACRO first_call() AS TABLE SELECT * FROM t, second_call();
            CREATE MACRO second_call() AS TABLE SELECT * FROM first_call();
            """, token);
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP VIEW IF EXISTS v RESTRICT", token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("DROP TABLE t CASCADE", token);
        await Assert.That(db.Current.Definitions.Macros.IsEmpty).IsTrue();
        await Assert.That(db.Current.Tables.IsEmpty).IsTrue();
    }

    /// <summary>Local names, calls, comparisons and literals do not introduce catalog references.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OnlyRelationSourcesBlockDrops()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteBatchAsync(
            """
            CREATE TABLE t (id INTEGER);
            CREATE TABLE u (id INTEGER);
            CREATE MACRO local_rows() AS TABLE WITH t AS (SELECT 1 AS id) SELECT * FROM t;
            CREATE MACRO comparison(t) AS 1 IS DISTINCT FROM t;
            CREATE MACRO deferred() AS TABLE SELECT * FROM missing;
            CREATE MACRO pair_rows() AS TABLE SELECT * FROM u, "t";
            CREATE MACRO shorthand() AS TABLE FROM t;
            CREATE VIEW independent AS SELECT count(*) AS n FROM range(1);
            """, token);
        await Assert.That(async () => await db.ExecuteSqlAsync("DROP TABLE t", token)).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("DROP TABLE t CASCADE", token);
        await Assert.That(db.Current.Definitions.Macros.ContainsKey("pair_rows")).IsFalse();
        await Assert.That(db.Current.Definitions.Macros.ContainsKey("shorthand")).IsFalse();
        await Assert.That(db.Current.Definitions.Macros.ContainsKey("comparison")).IsTrue();
        await Assert.That(db.Current.Definitions.Macros.ContainsKey("deferred")).IsTrue();
        await Assert.That(db.Current.Definitions.Macros.ContainsKey("local_rows")).IsTrue();
        await Assert.That(await ReadAsync(db.Current, "SELECT n FROM independent")).IsEqualTo("1");
    }

    /// <summary>Conditional drops still validate kind, grammar and dependencies.</summary>
    /// <param name="sql">Invalid drop.</param>
    /// <param name="error">Expected exception.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DROP VIEW IF EXISTS t CASCADE", typeof(InvalidOperationException))]
    [Arguments("DROP TABLE IF EXISTS v RESTRICT", typeof(InvalidOperationException))]
    [Arguments("DROP TABLE t RESTRICT CASCADE", typeof(FormatException))]
    [Arguments("DROP VIEW v CASCADE RESTRICT", typeof(FormatException))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsInvalidDrop(string sql, Type error) =>
        RejectsAsync("CREATE TABLE t (id INTEGER); CREATE VIEW v AS SELECT * FROM t", sql, error);

    /// <summary>Owned indexes follow their table and a referenced sequence survives.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OwnedIndexAndSequence() => ReadsAsync(
        """
        CREATE SEQUENCE ids;
        CREATE TABLE t (id BIGINT DEFAULT nextval('ids'));
        CREATE INDEX ix ON t(id);
        DROP TABLE t RESTRICT;
        DROP TABLE IF EXISTS t CASCADE;
        CREATE TABLE t (id BIGINT DEFAULT nextval('ids'));
        CREATE INDEX ix ON t(id);
        INSERT INTO t DEFAULT VALUES;
        CREATE VIEW v AS SELECT id FROM t;
        DROP VIEW v RESTRICT;
        DROP VIEW IF EXISTS v CASCADE
        """,
        "SELECT id FROM t",
        "1");
}

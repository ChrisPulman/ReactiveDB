// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Validates constraint seeks against index pages created by the SQLite provider.</summary>
public sealed class LiveRealConstraintSeekTests
{
    /// <summary>Provider table used for primary storage checks.</summary>
    private const string Readings = "readings";

    /// <summary>Checks descending inclusive bounds, case folding and row locators across interior pages.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CompositeDescendingRange() => WithSnapshotAsync(
        static command => command.CommandText =
            "PRAGMA page_size=512; CREATE TABLE readings (id INTEGER PRIMARY KEY, device TEXT, tick INTEGER, "
            + "UNIQUE(device COLLATE NOCASE, tick DESC));"
            + "WITH RECURSIVE ticks(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM ticks WHERE i<2048) "
            + "INSERT INTO readings SELECT 5000+i, CASE WHEN i%2=0 THEN 'A' ELSE 'a' END, i FROM ticks;",
        static async (snapshot, index) =>
        {
            const long high = 1500;
            const long low = 1496;
            const long rowBase = 5000;
            const int tick = 1;
            const int locator = 2;
            var rows = await snapshot.ReadIndexRangeAsync(index, ["a", high], ["A", low], CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.LongLength).IsEqualTo(high - low + 1);
            for (var i = 0; i < rows.Length; i++)
            {
                await Assert.That(rows[i][tick]).IsEqualTo(high - i);
                await Assert.That(rows[i][locator]).IsEqualTo(rowBase + high - i);
            }

            var point = await snapshot.SeekIndexAsync(index, ["a", high], CancellationToken.None).SingleAsync();
            await Assert.That(point[0]).IsEqualTo("A");
            await Assert.That(point[locator]).IsEqualTo(rowBase + high);
        });

    /// <summary>Checks the implicit integer storage key appended to a unique text index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task WithoutRowIdPreservesStoredKey() => WithSnapshotAsync(
        static command => command.CommandText =
            "CREATE TABLE items (id INTEGER PRIMARY KEY, code TEXT COLLATE RTRIM UNIQUE) WITHOUT ROWID;"
            + "INSERT INTO items VALUES (7,'east  '),(1,'west'),(9,'north');",
        static async (snapshot, index) =>
        {
            const long expectedId = 7;
            var row = await snapshot.SeekIndexAsync(index, ["east"], CancellationToken.None).SingleAsync();
            await Assert.That(row[0]).IsEqualTo("east  ");
            await Assert.That(row[1]).IsEqualTo(expectedId);
        });

    /// <summary>A foreign-key action must not consume the following UNIQUE constraint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ForeignKeyBeforeUnique() => WithSnapshotAsync(
        static command => command.CommandText =
            "CREATE TABLE p(id INTEGER PRIMARY KEY); INSERT INTO p VALUES (1),(2);"
            + "CREATE TABLE c(k TEXT REFERENCES p(id) ON DELETE SET DEFAULT ON UPDATE SET DEFAULT UNIQUE);"
            + "INSERT INTO c VALUES ('1'),('2');",
        static async (snapshot, index) =>
        {
            var row = await snapshot.SeekIndexAsync(index, ["2"], CancellationToken.None).SingleAsync();
            await Assert.That(row[0]).IsEqualTo("2");
        });

    /// <summary>SQLite folds only ASCII letters when matching column identifiers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NonAsciiNamesStayDistinct() => WithSnapshotAsync(
        static command => command.CommandText =
            "CREATE TABLE t([α] TEXT, [Α] TEXT COLLATE NOCASE UNIQUE); INSERT INTO t VALUES ('one','ABC'),('two','XYZ');",
        static async (snapshot, index) =>
        {
            var row = await snapshot.SeekIndexAsync(index, ["abc"], CancellationToken.None).SingleAsync();
            await Assert.That(row[0]).IsEqualTo("ABC");
        });

    /// <summary>Integer storage keys inherit their column collation during WITHOUT ROWID conversion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task IntegerPrimaryCollation() => WithSnapshotAsync(
        static command => command.CommandText =
            "CREATE TABLE t(id INTEGER, x TEXT, UNIQUE(id COLLATE NOCASE), PRIMARY KEY(id COLLATE NOCASE)) WITHOUT ROWID;"
            + "INSERT INTO t VALUES (1,'a'),(2,'b');",
        static async (snapshot, index) =>
        {
            var row = await snapshot.SeekIndexAsync(index, [1L], CancellationToken.None).SingleAsync();
            await Assert.That(row[0]).IsEqualTo(1L);
        });

    /// <summary>ASCII aliases still resolve while non-ASCII table, index and column names stay distinct.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DistinctSchemaObjects() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE tÄ(cÄ TEXT, cä TEXT COLLATE NOCASE, label AS (cä || cÄ));"
            + "CREATE TABLE tä(c TEXT);"
            + "CREATE INDEX iÄ ON tÄ(cä); CREATE INDEX iä ON tä(c);"
            + "INSERT INTO tÄ VALUES ('left','ABC'); INSERT INTO tä VALUES ('right');",
        static async snapshot =>
        {
            const string otherValue = "right";
            var row = await snapshot.ReadNamedRowsAsync("TÄ", CancellationToken.None).SingleAsync();
            await Assert.That(row["CÄ"]).IsEqualTo("left");
            await Assert.That(row["Cä"]).IsEqualTo("ABC");
            await Assert.That(row["LABEL"]).IsEqualTo("ABCleft");
            var other = await snapshot.ReadNamedRowsAsync("Tä", CancellationToken.None).SingleAsync();
            await Assert.That(other["C"]).IsEqualTo(otherValue);
            var folded = await snapshot.SeekIndexAsync("IÄ", ["abc"], CancellationToken.None).SingleAsync();
            await Assert.That(folded[0]).IsEqualTo("ABC");
            var exact = await snapshot.SeekIndexAsync("Iä", [otherValue], CancellationToken.None).SingleAsync();
            await Assert.That(exact[0]).IsEqualTo(otherValue);
        });

    /// <summary>Validates the selected physical storage direction when equivalent keys share a slot.</summary>
    /// <param name="definition">Provider schema scenario.</param>
    /// <param name="first">First key in physical order.</param>
    /// <param name="last">Final key in physical order.</param>
    /// <returns>Test completion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fixture scenario is unknown.</exception>
    [Test]
    [Arguments("inline", 3L, 1L)]
    [Arguments("deferred", 3L, 1L)]
    [Arguments("deferred-shared", 3L, 1L)]
    [Arguments("ascending-first", 1L, 3L)]
    [Arguments("descending-first", 3L, 1L)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task StorageDirection(string definition, long first, long last) => WithFileAsync(
        definition switch
        {
            "inline" => static command => command.CommandText =
                "CREATE TABLE readings(k INTEGER PRIMARY KEY DESC) WITHOUT ROWID;INSERT INTO readings VALUES (2),(1),(3);",
            "deferred" => static command => command.CommandText =
                "CREATE TABLE readings(k INTEGER, PRIMARY KEY(k DESC)) WITHOUT ROWID;INSERT INTO readings VALUES (2),(1),(3);",
            "deferred-shared" => static command => command.CommandText =
                "CREATE TABLE readings(k INTEGER, UNIQUE(k DESC), PRIMARY KEY(k)) WITHOUT ROWID;INSERT INTO readings VALUES (2),(1),(3);",
            "ascending-first" => static command => command.CommandText =
                "CREATE TABLE readings(k INT, UNIQUE(k ASC), PRIMARY KEY(k DESC)) WITHOUT ROWID;INSERT INTO readings VALUES (2),(1),(3);",
            "descending-first" => static command => command.CommandText =
                "CREATE TABLE readings(k INT, UNIQUE(k DESC), PRIMARY KEY(k ASC)) WITHOUT ROWID;INSERT INTO readings VALUES (2),(1),(3);",
            _ => throw new ArgumentOutOfRangeException(nameof(definition)),
        },
        async snapshot =>
        {
            const long middle = 2;
            var rows = await snapshot.ReadWithoutRowIdRangeAsync(Readings, [first], [middle], CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.LongLength).IsEqualTo(middle);
            await Assert.That(rows[0][0]).IsEqualTo(first);
            await Assert.That(rows[^1][0]).IsEqualTo(middle);
            var found = await snapshot.SeekWithoutRowIdAsync(Readings, [last], CancellationToken.None).SingleAsync();
            await Assert.That(found[0]).IsEqualTo(last);
        });

    /// <summary>Checks mixed-direction primary storage with key collation overrides and non-key payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task MixedStorage() => WithFileAsync(
        static command => command.CommandText =
            "PRAGMA page_size=512; CREATE TABLE readings(payload TEXT,device TEXT,tick INTEGER,"
            + "PRIMARY KEY(device COLLATE NOCASE,tick DESC)) WITHOUT ROWID;"
            + "WITH RECURSIVE ticks(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM ticks WHERE i<2048)"
            + " INSERT INTO readings SELECT 'payload',CASE WHEN i%2=0 THEN 'A' ELSE 'a' END,i FROM ticks;",
        static async snapshot =>
        {
            const long high = 1500;
            const long low = 1496;
            var rows = await snapshot.ReadWithoutRowIdRangeAsync(Readings, ["a", high], ["A", low], CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.LongLength).IsEqualTo(high - low + 1);
            for (var i = 0; i < rows.Length; i++)
            {
                await Assert.That(rows[i][1]).IsEqualTo(high - i);
                await Assert.That(rows[i][^1]).IsEqualTo("payload");
            }
        });

    /// <summary>Added fields retain literal defaults on old primary records and stored values on new records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NamedPrimaryEvolution() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE readings(temp REAL, device TEXT, tick INTEGER, doubled AS (temp * 2),"
            + " PRIMARY KEY(device COLLATE NOCASE,tick DESC)) WITHOUT ROWID;"
            + "INSERT INTO readings VALUES(3,'A',5);"
            + "ALTER TABLE readings ADD COLUMN unit TEXT DEFAULT 'C';"
            + "INSERT INTO readings VALUES(2.25,'a',4,'F'),(7,'B',3,NULL);",
        static async snapshot =>
        {
            const long high = 5;
            const long low = 4;
            const int expectedRows = 2;
            const double original = 3;
            const double recent = 2.25;
            const double twice = 6;
            var rows = await snapshot.ReadNamedWithoutRowIdRangeAsync(Readings, ["a", high], ["A", low], CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(expectedRows);
            await Assert.That(rows[0]["temp"]).IsEqualTo(original);
            await Assert.That(rows[0]["doubled"]).IsEqualTo(twice);
            await Assert.That(rows[0]["UNIT"]).IsEqualTo("C");
            await Assert.That(rows[1]["temp"]).IsEqualTo(recent);
            await Assert.That(rows[1]["unit"]).IsEqualTo("F");
            var last = await snapshot.SeekNamedWithoutRowIdAsync(Readings, ["b"], CancellationToken.None).SingleAsync();
            await Assert.That(last["unit"]).IsNull();
        });

    /// <summary>Mutating a binary key after creating the stream cannot retarget it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DetachedNamedBinaryKey() => WithFileAsync(
        static command => command.CommandText =
            "CREATE TABLE packets(payload TEXT, id BLOB PRIMARY KEY) WITHOUT ROWID;"
            + "INSERT INTO packets VALUES('start',x'0001'),('end',x'0101');",
        static async snapshot =>
        {
            byte[] key = [0, 1];
            var pending = snapshot.SeekNamedWithoutRowIdAsync("packets", [key], CancellationToken.None);
            key[0] = 1;
            var packet = await pending.SingleAsync();
            await Assert.That(packet["payload"]).IsEqualTo("start");
        });

    /// <summary>Seeks a partial descending index and restores non-key fields on a large rowid tree.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NamedSecondaryRowId() => WithFileAsync(
        static command => command.CommandText =
            "PRAGMA page_size=512; CREATE TABLE t(id INTEGER PRIMARY KEY, zone TEXT, tick INT, label TEXT, twice AS(tick*2));"
            + "CREATE INDEX active ON t(zone COLLATE NOCASE,tick DESC) WHERE tick%2=0;"
            + "WITH RECURSIVE seq(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM seq WHERE i<2048)"
            + " INSERT INTO t SELECT i-1000,'EAST',i,'live' FROM seq;",
        static async snapshot =>
        {
            const long high = 1004;
            const long low = 996;
            const long delta = 2;
            const long shift = 1000;
            var rows = await snapshot.ReadNamedIndexRangeAsync("active", ["east", high], ["EAST", low], CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.LongLength).IsEqualTo(((high - low) / delta) + 1);
            for (var i = 0; i < rows.Length; i++)
            {
                var tick = high - (i * delta);
                await Assert.That(rows[i]["id"]).IsEqualTo(tick - shift);
                await Assert.That(rows[i]["twice"]).IsEqualTo(tick * delta);
                await Assert.That(rows[i]["label"]).IsEqualTo("live");
            }
        });

    /// <summary>Retrieves wide non-indexed payloads and defaults through a composite primary locator.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NamedSecondaryComposite() => WithFileAsync(
        static command => command.CommandText =
            "PRAGMA page_size=512; CREATE TABLE t(body BLOB, device TEXT COLLATE NOCASE,tick INTEGER, kind TEXT,"
            + " PRIMARY KEY(device,tick DESC)) WITHOUT ROWID;"
            + "CREATE INDEX by_kind ON t(kind,device COLLATE BINARY,tick DESC);"
            + "WITH RECURSIVE seq(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM seq WHERE i<240)"
            + " INSERT INTO t SELECT zeroblob(1200),'Unit',i,CASE WHEN i%80=0 THEN 'hit' ELSE 'skip' END FROM seq;"
            + "ALTER TABLE t ADD COLUMN units TEXT DEFAULT 'ms';",
        static async snapshot =>
        {
            const int expected = 3;
            const int size = 1200;
            const long stride = 80;
            var rows = await snapshot.SeekNamedIndexAsync("by_kind", ["hit"], CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(expected);
            for (var i = 0; i < rows.Length; i++)
            {
                await Assert.That(rows[i]["tick"]).IsEqualTo((expected - i) * stride);
                await Assert.That(rows[i]["units"]).IsEqualTo("ms");
                await Assert.That(rows[i]["body"] is byte[] { Length: size }).IsTrue();
            }
        });

    /// <summary>Closes the provider before opening the generated file as an immutable snapshot.</summary>
    /// <param name="setup">Provider schema and data command.</param>
    /// <param name="check">Checks using the unique catalog index name.</param>
    /// <returns>Test completion.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task WithSnapshotAsync(Action<SqliteCommand> setup, Func<SqliteSnapshot, string, Task> check) =>
        WithFileAsync(setup, async snapshot =>
        {
            var index = await snapshot.ReadSchemaAsync(CancellationToken.None).SingleAsync(static entry => entry.Type == "index");
            await Assert.That(index.Sql).IsNull();
            await check(snapshot, index.Name);
        });

    /// <summary>Creates the file and keeps it alive for all snapshot checks.</summary>
    /// <param name="setup">Provider schema and data command.</param>
    /// <param name="check">Checks for the closed provider file.</param>
    /// <returns>Test completion.</returns>
    private static async Task WithFileAsync(Action<SqliteCommand> setup, Func<SqliteSnapshot, Task> check)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "source.sqlite");
            var options = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
            await using (var connection = new SqliteConnection(options.ToString()))
            {
                await connection.OpenAsync(CancellationToken.None);
                await LiveRealFixture.ExecuteAsync(connection, setup);
            }

            await using var snapshot = await SqliteSnapshot.OpenAsync(path, CancellationToken.None);
            await check(snapshot);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}

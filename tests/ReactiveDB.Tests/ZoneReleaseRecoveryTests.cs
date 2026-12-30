// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Opens files that were written with another IANA release.</summary>
/// <remarks>America/Asuncion had UTC-4 in July 2025 until release 2024b, and has UTC-3 in the embedded release.</remarks>
public sealed class ZoneReleaseRecoveryTests
{
    /// <summary>Fixture with the segments that this version writes.</summary>
    private const string Zones = "zones-2024b";

    /// <summary>First journal version of the fixtures.</summary>
    private const int Inserted = 8;

    /// <summary>Journal version that moves a row to a time where its key differs between the releases.</summary>
    private const int Updated = 9;

    /// <summary>Journal version that deletes a row.</summary>
    private const int Deleted = 10;

    /// <summary>Reads the rows with a computed key.</summary>
    private const string Days = "SELECT CAST(day AS VARCHAR) || ' ' || note AS v FROM days ORDER BY day";

    /// <summary>Time that is on 30 June in both releases.</summary>
    private const string Noon = "2025-06-30 12:00:00";

    /// <summary>Time that is on 1 July with the embedded release and on 30 June with release 2024b.</summary>
    private const string Early = "2025-07-01 03:30:00";

    /// <summary>Local day of the early time with the embedded release.</summary>
    private const string FirstOfJuly = "2025-07-01";

    /// <summary>Statement that requests a checkpoint.</summary>
    private const string Checkpoint = "CHECKPOINT";

    /// <summary>Declares a table whose key depends on the zone rules.</summary>
    private const string CreateDays =
        "CREATE TABLE days (happened TIMESTAMPTZ, note VARCHAR, day DATE GENERATED ALWAYS AS (CAST(happened AT TIME ZONE 'America/Asuncion' AS DATE)), PRIMARY KEY (day))";

    /// <summary>A pinned file of release 2024b opens with the rules of the embedded release and stays unchanged until a write.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FixtureOfOtherReleaseOpensWithEmbeddedRules()
    {
        using var file = ZoneReleaseFile.Copy(Zones, Inserted, Updated, Deleted);
        var checkpoint = await File.ReadAllBytesAsync(file.Path);
        await Assert.That(await ZoneReleaseFile.PayloadAsync(file.Path)).Contains("\"2024b\"");
        await using (var database = await file.OpenAsync())
        {
            await AssertFixtureAsync(database);
            await Assert.That(await File.ReadAllBytesAsync(file.Path)).IsEquivalentTo(checkpoint);
            await Assert.That(Directory.GetFiles($"{file.Path}.wal").Length).IsEqualTo(Deleted - Inserted + 1);

            // The stored row violates its check with the embedded rules. It stays readable, and a new row is refused.
            await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO early VALUES (2, '2025-07-02 12:00:00+00')", CancellationToken.None))
                .Throws<InvalidOperationException>();
            _ = await database.ExecuteSqlAsync("INSERT INTO days (happened, note) VALUES ('2025-06-30 12:00:00+00', 'new')", CancellationToken.None);
        }

        const string expected = "2025-06-30 new|2025-07-01 moved|2025-07-05 kept";
        await Assert.That(await file.ReadAsync(Days)).IsEqualTo(expected);
        await Assert.That(await ZoneReleaseFile.PayloadAsync(file.Segment(Deleted + 1))).Contains("\"2025b\"");
        _ = await file.RunAsync(Checkpoint);
        await Assert.That(await ZoneReleaseFile.PayloadAsync(file.Path)).Contains("\"2025b\"");
        await Assert.That(await file.ReadAsync(Days)).IsEqualTo(expected);
        await Assert.That(await file.ReadAsync("SELECT count(*) AS v FROM early")).IsEqualTo("1");
    }

    /// <summary>A crash after the rebuild, or during the first write with the embedded release, leaves the earlier state.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CrashAfterRebuildKeepsTheFile()
    {
        const string expected = "2025-07-01 moved|2025-07-05 kept";
        const string insert = "INSERT INTO days (happened, note) VALUES ('2025-06-30 12:00:00+00', 'new')";
        using var file = ZoneReleaseFile.Copy(Zones, Inserted, Updated, Deleted);
        var checkpoint = await File.ReadAllBytesAsync(file.Path);
        _ = await file.RunAsync(insert);
        var segment = file.Segment(Deleted + 1);
        var content = await File.ReadAllBytesAsync(segment);
        File.Delete(segment);

        // The process stopped before it published the first segment, at several lengths of the staged file.
        foreach (var length in (int[])[0, 1, content.Length - 1, content.Length])
        {
            var truncated = $"{segment}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(truncated, content[..length]);
            await Assert.That(await file.ReadAsync(Days)).IsEqualTo(expected);
            await StagedFileAssertions.AssertDiscardedAsync(truncated);
            await Assert.That((await File.ReadAllBytesAsync(file.Path)).AsSpan().SequenceEqual(checkpoint)).IsTrue();
        }

        // A handle that denies sharing prevents cleanup without changing the recovered state.
        var staged = $"{segment}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllBytesAsync(staged, content);
        await using (new FileStream(staged, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.That(await file.ReadAsync(Days)).IsEqualTo(expected);
            await Assert.That(File.Exists(staged)).IsTrue();
            await Assert.That((await File.ReadAllBytesAsync(file.Path)).AsSpan().SequenceEqual(checkpoint)).IsTrue();
        }

        // The next open attempts cleanup after the denying handle closes.
        await Assert.That(await file.ReadAsync(Days)).IsEqualTo(expected);
        await StagedFileAssertions.AssertDiscardedAsync(staged);
        await Assert.That((await File.ReadAllBytesAsync(file.Path)).AsSpan().SequenceEqual(checkpoint)).IsTrue();

        await File.WriteAllBytesAsync(segment, content);
        await Assert.That(await file.ReadAsync(Days)).IsEqualTo($"2025-06-30 new|{expected}");

        // The checkpoint of the embedded release was published, but the covered segments of both releases remain.
        var segments = new Dictionary<string, byte[]>();
        foreach (var name in Directory.GetFiles($"{file.Path}.wal", "*.wal"))
        {
            segments.Add(name, await File.ReadAllBytesAsync(name));
        }

        _ = await file.RunAsync(Checkpoint);
        foreach (var (name, bytes) in segments)
        {
            await File.WriteAllBytesAsync(name, bytes);
        }

        await Assert.That(await file.ReadAsync(Days)).IsEqualTo($"2025-06-30 new|{expected}");
    }

    /// <summary>Verification and an in-memory restore use the embedded rules too, and change no file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadOnlyPathsUseEmbeddedRules()
    {
        using var file = ZoneReleaseFile.Copy(Zones, Inserted, Updated, Deleted);
        var before = await File.ReadAllBytesAsync(file.Path);
        var report = await DatabaseIntegrity.CheckAsync(file.Path, new(), CancellationToken.None);
        await Assert.That(report).IsNotNull();
        await Assert.That(await File.ReadAllBytesAsync(file.Path)).IsEquivalentTo(before);
        var memory = await Database.FromCheckpointAsync(before, new(), CancellationToken.None);
        var row = await memory.Current.QuerySql("SELECT CAST(local AS VARCHAR) AS v FROM events WHERE id = 1", CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo("2025-07-01 09:00:00");
    }

    /// <summary>An earlier writer does not record which row a computed key replaced. The journal is refused, and its checkpoint opens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnlistedReplacementIsRefused()
    {
        using (var file = ZoneReleaseFile.Copy("unlisted-2024b", Inserted, Updated, Deleted))
        {
            var segment = await File.ReadAllBytesAsync(file.Segment(Updated));
            var failure = await Assert.ThrowsAsync<InvalidDataException>(async () => await file.RunAsync());
            await Assert.That(failure!.Message).Contains("'days'");
            await Assert.That(failure.Message).Contains("run a checkpoint");
            await Assert.That(await File.ReadAllBytesAsync(file.Segment(Updated))).IsEquivalentTo(segment);
        }

        using var covered = ZoneReleaseFile.Copy("unlisted-2024b", Inserted);
        await Assert.That(await covered.ReadAsync(Days)).IsEqualTo("2025-06-30 moved|2025-07-05 kept|2025-07-09 removed");
        await Assert.That(await covered.ReadAsync("SELECT CAST(local AS VARCHAR) AS v FROM events ORDER BY id"))
            .IsEqualTo("2025-07-01 09:00:00|2025-07-01 00:30:00|2025-01-01 09:00:00");
    }

    /// <summary>The journal lists both versions of a row only when its key depends on zone rules, also after a schema change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JournalListsReplacedRowsOfZonedKeys()
    {
        using var file = new ZoneReleaseFile();
        var version = await file.RunAsync(
            CreateDays,
            "CREATE TABLE names (name VARCHAR, code VARCHAR GENERATED ALWAYS AS (lower(name)), note VARCHAR, PRIMARY KEY (code))",
            "INSERT INTO days (happened, note) VALUES ('2025-07-01 12:00:00+00', 'first')",
            "INSERT INTO names (name, note) VALUES ('A', 'first')",
            "ALTER TABLE days RENAME COLUMN note TO remark",
            "UPDATE days SET remark = 'second'",
            "UPDATE names SET note = 'second'");
        await Assert.That(await ZoneReleaseFile.PayloadAsync(file.Segment(version - 1)))
            .EndsWith("[[\"2025-07-01 12:00:00\\u002B00:00\",\"second\"]],[[\"2025-07-01 12:00:00\\u002B00:00\",\"second\"],[\"2025-07-01 12:00:00\\u002B00:00\",\"first\"]]]]");
        await Assert.That(await ZoneReleaseFile.PayloadAsync(file.Segment(version))).EndsWith("[[\"A\",\"second\"]],[]]]");
        await Assert.That(await file.ReadAsync("SELECT remark AS v FROM days")).IsEqualTo("second");
    }

    /// <summary>Segments of another release can follow a checkpoint of the embedded release, and the reverse.</summary>
    /// <param name="table">Table declaration.</param>
    /// <param name="insert">First row.</param>
    /// <param name="update">Replacement of the first row.</param>
    /// <param name="index">Index created in the journal.</param>
    /// <param name="query">Final state.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(
        CreateDays,
        "INSERT INTO days (happened, note) VALUES ('2025-07-01 12:00:00+00', 'a')",
        "UPDATE days SET note = 'b'",
        "CREATE UNIQUE INDEX n ON days (note)",
        "SELECT CAST(day AS VARCHAR) || note AS v FROM days WHERE note = 'b'",
        "2025-07-01b")]
    [Arguments(
        "CREATE TABLE t (name VARCHAR, code VARCHAR GENERATED ALWAYS AS (lower(name)), note VARCHAR, PRIMARY KEY (code))",
        "INSERT INTO t (name, note) VALUES ('A', 'a')",
        "UPDATE t SET note = 'b'",
        "CREATE INDEX n ON t (note)",
        "SELECT code || note AS v FROM t WHERE note = 'b'",
        "ab")]
    [Arguments(
        "CREATE TABLE t (id INTEGER, twice INTEGER GENERATED ALWAYS AS (id * 2))",
        "INSERT INTO t (id) VALUES (1)",
        "UPDATE t SET id = 3",
        "CREATE INDEX n ON t (twice)",
        "SELECT twice AS v FROM t WHERE twice = 6",
        "6")]
    [Arguments(
        "CREATE TABLE t (id INTEGER PRIMARY KEY, a INTEGER, twice INTEGER GENERATED ALWAYS AS (a * 2), UNIQUE (twice))",
        "INSERT INTO t (id, a) VALUES (1, 1)",
        "UPDATE t SET a = 3",
        "CREATE INDEX n ON t (a)",
        "SELECT twice AS v FROM t WHERE a = 3",
        "6")]
    public async Task ReleasesCanAlternate(string table, string insert, string update, string index, string query, string expected)
    {
        using var file = new ZoneReleaseFile();
        var version = await file.RunAsync(table, insert, Checkpoint, update, index, update);
        const int statements = 3;
        for (var offset = 0; offset < statements; offset++)
        {
            await Assert.That(await file.ReadAsync(query)).IsEqualTo(expected);
            _ = await ZoneReleaseFile.RecordAsync(file.Segment(version - offset));
        }

        await Assert.That(await file.ReadAsync(query)).IsEqualTo(expected);
        _ = await ZoneReleaseFile.RecordAsync(file.Path);
        await Assert.That(await file.ReadAsync(query)).IsEqualTo(expected);
        await Assert.That(await file.RunAsync(update, Checkpoint)).IsEqualTo(version + 1);
        await Assert.That(await file.ReadAsync(query)).IsEqualTo(expected);
    }

    /// <summary>Full-text indexes of a deferred table are rebuilt.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndexesInCheckpointAreRebuilt()
    {
        using var file = new ZoneReleaseFile();
        _ = await file.RunAsync(CreateDays, "CREATE INDEX n ON days (note)", "INSERT INTO days (happened, note) VALUES ('2025-07-01 12:00:00+00', 'a')", Checkpoint);
        _ = await ZoneReleaseFile.RecordAsync(file.Path);
        await Assert.That(await file.ReadAsync("SELECT CAST(day AS VARCHAR) AS v FROM days WHERE note = 'a'")).IsEqualTo(FirstOfJuly);
    }

    /// <summary>Two rows whose computed keys become equal are reported by table, and the file stays unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CollidingKeysNameTheTable()
    {
        using var file = new ZoneReleaseFile();
        _ = await file.RunAsync(CreateDays, "INSERT INTO days (happened, note) VALUES ('2025-07-01 12:00:00+00', 'a'), ('2025-07-02 12:00:00+00', 'b')", Checkpoint);

        // With release 2024b, the second time is on 30 June.
        _ = await ZoneReleaseFile.RecordAsync(file.Path, ("2025-07-02 12:00:00", Early));
        var before = await File.ReadAllBytesAsync(file.Path);
        var failure = await Assert.ThrowsAsync<InvalidDataException>(async () => await file.RunAsync());
        await Assert.That(failure!.Message).Contains("table 'days'");
        await Assert.That(failure.Message).Contains("2025b");
        await Assert.That(await File.ReadAllBytesAsync(file.Path)).IsEquivalentTo(before);
    }

    /// <summary>A generated value that the embedded rules cannot compute is reported by table.</summary>
    /// <param name="type">Declared type of the computed key.</param>
    /// <param name="expression">Expression of the computed key.</param>
    /// <param name="valid">Text stored by the writer.</param>
    /// <param name="stored">Text that has no value with the embedded release.</param>
    /// <param name="message">Expected part of the failure.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TIMESTAMPTZ", "strptime(a, '%Y-%m-%d %H:%M:%S %Z')", "2024-10-07 00:30:00 America/Asuncion", "2024-10-06 00:30:00 America/Asuncion", "table 't'")]
    [Arguments("INTEGER", "CAST(a AS INTEGER)", "1928374650", "x928374650", "Malformed")]
    public async Task UncomputableKeysAreReported(string type, string expression, string valid, string stored, string message)
    {
        using var file = new ZoneReleaseFile();
        _ = await file.RunAsync($"CREATE TABLE t (a VARCHAR, k {type} GENERATED ALWAYS AS ({expression}), PRIMARY KEY (k))", $"INSERT INTO t (a) VALUES ('{valid}')", Checkpoint);
        _ = await ZoneReleaseFile.RecordAsync(file.Path, (valid, stored));
        var failure = await Assert.ThrowsAsync<InvalidDataException>(async () => await file.RunAsync());
        await Assert.That(failure!.Message).Contains(message);
    }

    /// <summary>A key with a constant zone conversion depends on zone rules too, because each row evaluates the constant.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstantZoneInKeyIsRecomputed()
    {
        using var file = new ZoneReleaseFile();
        const string key = "id + EXTRACT(hour FROM timezone('America/Asuncion', TIMESTAMP '2025-07-01 12:00:00') AT TIME ZONE 'UTC')";
        var version = await file.RunAsync($"CREATE TABLE t (id BIGINT, k BIGINT GENERATED ALWAYS AS ({key}), PRIMARY KEY (k))", "INSERT INTO t (id) VALUES (1)", Checkpoint, "UPDATE t SET id = 2");
        _ = await ZoneReleaseFile.RecordAsync(file.Path);
        _ = await ZoneReleaseFile.RecordAsync(file.Segment(version));
        await Assert.That(await file.ReadAsync("SELECT k AS v FROM t")).IsEqualTo("17");
    }

    /// <summary>A computed reference follows the embedded rules. It stays readable without a parent, and new rows are enforced.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComputedReferenceStaysReadable()
    {
        using var file = new ZoneReleaseFile();
        _ = await file.RunAsync(
            "CREATE TABLE plain (day DATE PRIMARY KEY)",
            "CREATE TABLE visits (id INTEGER PRIMARY KEY, happened TIMESTAMPTZ, day DATE GENERATED ALWAYS AS (CAST(happened AT TIME ZONE 'America/Asuncion' AS DATE)), "
                + "FOREIGN KEY (day) REFERENCES plain (day))",
            "INSERT INTO plain VALUES ('2025-06-30')",
            "INSERT INTO visits (id, happened) VALUES (1, '2025-06-30 12:00:00+00')",
            Checkpoint);

        // With release 2024b, this time is also on 30 June.
        _ = await ZoneReleaseFile.RecordAsync(file.Path, (Noon, Early));
        await using var database = await file.OpenAsync();
        await Assert.That(await ZoneReleaseFile.ReadAsync(database, "SELECT CAST(day AS VARCHAR) AS v FROM visits")).IsEqualTo(FirstOfJuly);
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO visits (id, happened) VALUES (2, '2025-07-01 03:30:00+00')", CancellationToken.None))
            .Throws<InvalidOperationException>();
    }

    /// <summary>A check over a computed value does not hide its row when only the generated column uses zone rules.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChecksOfComputedValuesDoNotHideRows()
    {
        using var file = new ZoneReleaseFile();
        _ = await file.RunAsync(
            "CREATE TABLE t (happened TIMESTAMPTZ, day DATE GENERATED ALWAYS AS (CAST(happened AT TIME ZONE 'America/Asuncion' AS DATE)), CHECK (day < DATE '2025-07-01'))",
            "INSERT INTO t (happened) VALUES ('2025-06-30 12:00:00+00')",
            Checkpoint);
        _ = await ZoneReleaseFile.RecordAsync(file.Path, (Noon, Early));
        await using var database = await file.OpenAsync();
        await Assert.That(await ZoneReleaseFile.ReadAsync(database, "SELECT CAST(day AS VARCHAR) AS v FROM t")).IsEqualTo(FirstOfJuly);
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO t (happened) VALUES ('2025-07-01 03:30:00+00')", CancellationToken.None))
            .Throws<InvalidOperationException>();
    }

    /// <summary>A row whose reference has no parent with the embedded rules stays readable. New references are enforced.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrphanedReferenceStaysReadable()
    {
        using var file = new ZoneReleaseFile();
        _ = await file.RunAsync(
            CreateDays,
            "CREATE TABLE visits (id INTEGER PRIMARY KEY, day DATE REFERENCES days (day))",
            "INSERT INTO days (happened, note) VALUES ('2025-06-30 12:00:00+00', 'a')",
            "INSERT INTO visits VALUES (1, '2025-06-30')",
            Checkpoint);

        // With release 2024b, this time is also on 30 June.
        _ = await ZoneReleaseFile.RecordAsync(file.Path, (Noon, Early));
        const string visits = "SELECT CAST(day AS VARCHAR) AS v FROM visits";
        await using (var database = await file.OpenAsync())
        {
            await Assert.That(await ZoneReleaseFile.ReadAsync(database, visits)).IsEqualTo("2025-06-30");
            await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO visits VALUES (2, '2025-06-30')", CancellationToken.None))
                .Throws<InvalidOperationException>();
            _ = await database.ExecuteSqlAsync("INSERT INTO visits VALUES (3, '2025-07-01')", CancellationToken.None);
            await Assert.That(async () => await database.ExecuteSqlAsync("DELETE FROM days", CancellationToken.None)).Throws<InvalidOperationException>();
            await database.CheckpointAsync(CancellationToken.None);
        }

        await Assert.That(await file.ReadAsync($"{visits} ORDER BY id")).IsEqualTo("2025-06-30|2025-07-01");
    }

    /// <summary>A check that fails or cannot be evaluated with the embedded rules does not hide its row. Other checks stay enforced.</summary>
    /// <param name="check">Check expression.</param>
    /// <param name="valid">Text accepted by the writer.</param>
    /// <param name="stored">Text in the file.</param>
    /// <param name="opens">Whether the file opens.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("strptime(a, '%Y-%m-%d %H:%M:%S %Z') IS NOT NULL", "2024-10-07 00:30:00 America/Asuncion", "2024-10-06 00:30:00 America/Asuncion", true)]
    [Arguments("CAST(a AS TIMESTAMPTZ) < timezone('America/Asuncion', TIMESTAMP '2024-10-07 00:30:00')", "2024-01-01 00:00:00+00", "2025-01-01 00:00:00+00", true)]
    [Arguments("a <> 'x'", "y", "x", false)]
    [Arguments("CAST(a AS INTEGER) > 0", "12345", "x2345", false)]
    public async Task ZonedChecksDoNotHideRows(string check, string valid, string stored, bool opens)
    {
        using var file = new ZoneReleaseFile();
        _ = await file.RunAsync($"CREATE TABLE t (a VARCHAR, CHECK ({check}))", $"INSERT INTO t VALUES ('{valid}')", Checkpoint);
        var row = valid.Replace("+", "\\u002B", StringComparison.Ordinal);
        _ = await ZoneReleaseFile.RecordAsync(file.Path, ($",\"{row}\"]", $",\"{stored}\"]"));
        if (opens)
        {
            await Assert.That(await file.ReadAsync("SELECT a AS v FROM t")).IsEqualTo(stored);
        }
        else
        {
            await Assert.That(async () => await file.RunAsync()).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks the state that the embedded rules give for the pinned fixture.</summary>
    /// <param name="database">Open fixture.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertFixtureAsync(DatabaseFile database)
    {
        await Assert.That(await ZoneReleaseFile.ReadAsync(database, "SELECT CAST(local AS VARCHAR) AS v FROM events ORDER BY id"))
            .IsEqualTo("2025-07-01 09:00:00|2025-07-01 00:30:00|2025-01-01 09:00:00");
        await Assert.That(await ZoneReleaseFile.ReadAsync(database, "SELECT id AS v FROM events WHERE local = TIMESTAMP '2025-07-01 09:00:00'")).IsEqualTo("1");
        await Assert.That(await ZoneReleaseFile.ReadAsync(database, "SELECT count(*) AS v FROM events WHERE local = TIMESTAMP '2025-07-01 08:00:00'")).IsEqualTo("0");
        await Assert.That(await ZoneReleaseFile.ReadAsync(database, Days)).IsEqualTo("2025-07-01 moved|2025-07-05 kept");
        await Assert.That(await ZoneReleaseFile.ReadAsync(database, "SELECT note AS v FROM days WHERE day = DATE '2025-07-01'")).IsEqualTo("moved");
        await Assert.That(await ZoneReleaseFile.ReadAsync(database, "SELECT count(*) AS v FROM early")).IsEqualTo("1");
    }
}

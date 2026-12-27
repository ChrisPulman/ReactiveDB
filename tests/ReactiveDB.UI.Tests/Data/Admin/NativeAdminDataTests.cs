// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Tests.Data.Admin;

/// <summary>Checks the lists and remarks about a ReactiveDB database.</summary>
public sealed class NativeAdminDataTests
{
    /// <summary>One gibibyte.</summary>
    private const long Gibibyte = 1L << 30;

    /// <summary>Rows of the example table.</summary>
    private const int Rows = 1_000;

    /// <summary>Smallest plausible size of the example table.</summary>
    private const long SmallestSize = 10_000;

    /// <summary>Largest plausible size of the example table.</summary>
    private const long LargestSize = 30_000;

    /// <summary>Entries of a long change log.</summary>
    private const int ManyEntries = 5_000;

    /// <summary>Columns of the example table.</summary>
    private const int ItemColumns = 2;

    /// <summary>Options that every database has.</summary>
    private const int LeastSettings = 6;

    /// <summary>Script with items and notes, of which two indexes find rows by the same columns, a third one by fewer, and a fourth one only some of the rows.</summary>
    private const string Tables = """
        CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR); CREATE TABLE notes (a INTEGER, b VARCHAR);
        CREATE INDEX ix_aa ON notes (a, b) WHERE b IS NOT NULL;
        CREATE INDEX ix_ab ON notes (a, b); CREATE INDEX ix_a ON notes (a); CREATE INDEX ix_ba ON notes (b, a);
        """;

    /// <summary>Script that creates the first state of a comparison.</summary>
    private const string FirstState = """
        CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO items VALUES (1, 'a'), (2, 'b'), (3, 'c');
        CREATE TABLE gone (x INTEGER); CREATE TABLE same (x INTEGER);
        """;

    /// <summary>Script that changes the first state.</summary>
    private const string Changes = """
        DELETE FROM items WHERE id = 1; UPDATE items SET name = 'z' WHERE id = 2; INSERT INTO items VALUES (4, 'd'), (5, 'e');
        DROP TABLE gone; CREATE TABLE fresh (x INTEGER);
        """;

    /// <summary>Tables have exact row counts and an estimated size, and the health check names what can be improved.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TablesAndHealthDescribeTheDatabase()
    {
        await using var session = CreateSession();
        await RunAsync(session, Tables);
        await RunAsync(session, $"INSERT INTO items SELECT i, 'name of ' || i FROM range({Rows}) r(i);");
        var tables = await NativeReports.TablesAsync(session.Snapshot, CancellationToken.None);
        await Assert.That(tables.Row(0).Text(AdminNames.Table)).IsEqualTo("items");
        await Assert.That(tables.Row(0).Whole(AdminNames.Rows)).IsEqualTo(Rows);
        await Assert.That(tables.Row(0).Whole(NativeReports.EstimatedSize)!.Value).IsBetween(SmallestSize, LargestSize);
        await Assert.That(tables.Row(1).Whole(NativeReports.EstimatedSize)).IsEqualTo(0);

        var findings = await NativeHealth.CheckAsync(session, CancellationToken.None);
        await Assert.That(string.Join('|', findings.ConvertAll(static finding => finding.Title))).IsEqualTo("Only in memory|1 table without a primary key|1 superfluous index");
        await Assert.That(findings[0].Level).IsEqualTo(FindingLevel.Warning);
        var advice = await NativeReports.IndexAdviceAsync(session.Snapshot, CancellationToken.None);
        await Assert.That(advice.Rows.Length).IsEqualTo(1);
        await Assert.That(advice.Row(0).Text(AdminNames.Index)).IsEqualTo("ix_ba");
        var facts = await NativeHealth.ContentsAsync(session, CancellationToken.None);
        await Assert.That(string.Join(", ", facts.ConvertAll(static fact => $"{fact.Name} {fact.Value}"))).StartsWith("Tables 2, Rows 1,000");
    }

    /// <summary>The remark about the size changes with the share of the limit.</summary>
    /// <param name="gibibytes">Size of the file.</param>
    /// <param name="level">Expected importance, or null for no remark.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0.5, null)]
    [Arguments(1.2, "Warning")]
    [Arguments(1.9, "Danger")]
    [Arguments(2.5, "Danger")]
    public async Task SizeLimitIsAnnouncedEarly(double gibibytes, string? level)
    {
        var bytes = (long)(gibibytes * Gibibyte);
        await Assert.That(NativeHealth.CheckSize(bytes, 0)?.Level.ToString()).IsEqualTo(level);
        await Assert.That(NativeHealth.CheckSize(0, bytes)?.Level.ToString()).IsEqualTo(level);
    }

    /// <summary>A long change log is worth a merge, a short one is not.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OnlyLongLogsAreReported()
    {
        await Assert.That(NativeHealth.CheckLog(0, 1, 1)).IsNull();
        await Assert.That(NativeHealth.CheckLog(0, 1, ManyEntries)!.Command).IsEqualTo(NativeHealth.MergeCommand);
        await Assert.That(NativeHealth.CheckLog(0, Gibibyte, 1)).IsNotNull();
        await Assert.That(NativeHealth.CheckLog(Gibibyte, Gibibyte - 1, 1)).IsNull();
    }

    /// <summary>A comparison counts new, removed and changed rows and names new and dropped tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComparisonFindsEveryChange()
    {
        await using var session = CreateSession();
        await RunAsync(session, FirstState);
        var before = session.Snapshot;
        await RunAsync(session, Changes);
        var table = await NativeReports.CompareAsync(before, session.Snapshot, CancellationToken.None);
        var lines = Array.ConvertAll(table.Rows, static row => string.Join(' ', row[1..]));
        Array.Sort(lines, StringComparer.Ordinal);
        await Assert.That(string.Join('|', lines)).IsEqualTo("fresh New  0 0  |gone Dropped 0   0 |items Changed rows 3 4 2 1 1");
    }

    /// <summary>Segments, settings, versions and databases can be read from a file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsOfFileCanBeRead()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await SourceFactory.OpenDatabaseAsync(directory.File("shop.dbrx"), new NativeOpenOptions { Create = true }, CancellationToken.None);
        await RunAsync(session, "CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO items VALUES (1, 'a');");
        var segments = await NativeQueries.Segments("items").ReadAsync(session.Snapshot, CancellationToken.None);
        await Assert.That(segments.Rows.Length).IsEqualTo(ItemColumns);
        await Assert.That((await NativeQueries.Settings.ReadAsync(session.Snapshot, CancellationToken.None)).Rows.Length).IsGreaterThanOrEqualTo(LeastSettings);
        var extensions = await NativeQueries.Extensions.ReadAsync(session.Snapshot, CancellationToken.None);
        await Assert.That(extensions.Find(AdminNames.Name, "spatial")!.Flag(NativeQueries.Loaded)).IsTrue();
        await Assert.That(extensions.Find(AdminNames.Name, "icu")!.Flag(NativeQueries.Loaded)).IsFalse();
        var versions = await NativeReports.VersionsAsync(session, CancellationToken.None);
        await Assert.That(versions.Row(0).Whole(AdminNames.Version)).IsEqualTo(session.Snapshot.Version);
        await Assert.That(versions.Row(versions.Rows.Length - 1).Text(AdminNames.Kind)).IsEqualTo(NativeReports.BaseVersion);
        await Assert.That(NativeReports.Databases(session).Rows.Length).IsEqualTo(1);
        var facts = await NativeHealth.SizeAsync(session, CancellationToken.None);
        await Assert.That(facts.Find(static fact => fact.Share is not null)!.Value).IsEqualTo("0%");
    }

    /// <summary>Creates a session in memory.</summary>
    /// <returns>The session.</returns>
    private static NativeSession CreateSession() => new(NativeStore.CreateMemory(null), "memory", "In memory");

    /// <summary>Runs a script.</summary>
    /// <param name="session">Session.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Completion of the script.</returns>
    private static async Task RunAsync(NativeSession session, string sql) => _ = await session.ExecuteAsync(sql, CancellationToken.None);
}

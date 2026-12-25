// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Checks the maintenance of database files.</summary>
public sealed class NativeMaintenanceTests
{
    /// <summary>Creates a table.</summary>
    private const string Setup = "CREATE TABLE t (id INTEGER PRIMARY KEY)";

    /// <summary>Adds the first row.</summary>
    private const string First = "INSERT INTO t VALUES (1)";

    /// <summary>Adds the second row.</summary>
    private const string Second = "INSERT INTO t VALUES (2)";

    /// <summary>Reads every row.</summary>
    private const string Query = "SELECT id FROM t ORDER BY id";

    /// <summary>Both rows.</summary>
    private const string Both = "1;2";

    /// <summary>Merging the change log keeps the layout of the file, also when it is written as SQL.</summary>
    /// <param name="format">Layout of the file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(nameof(CheckpointFormat.Compact))]
    [Arguments(nameof(CheckpointFormat.Paged))]
    [Arguments(nameof(CheckpointFormat.Incremental))]
    public async Task CheckpointKeepsFormat(string format)
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(directory.File("format.dbrx"), true);
        var expected = Enum.Parse<CheckpointFormat>(format);
        _ = await SessionReader.TextAsync(session, $"{Setup}; {First}");
        await NativeMaintenance.ConvertAsync(session.Store, expected, null, CancellationToken.None);
        await Assert.That(await NativeMaintenance.FormatAsync(session.Store, CancellationToken.None)).IsEqualTo(expected);
        await using var channel = session.OpenChannel();
        await Assert.That(await ScriptReader.MessageAsync(channel, $"{Second}; -- now\nCHECKPOINT")).Contains("Merged");
        await Assert.That(await NativeMaintenance.FormatAsync(session.Store, CancellationToken.None)).IsEqualTo(expected);
        var versions = await NativeMaintenance.VersionsAsync(session.Location, CancellationToken.None);
        await Assert.That(versions[0].Version).IsEqualTo(session.Snapshot.Version);
        await Assert.That(versions.Count).IsEqualTo(1);
    }

    /// <summary>Backups of files and of databases in memory can be restored, plain or compressed.</summary>
    /// <param name="extension">Extension of the backup.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(NativeMaintenance.GzipExtension)]
    [Arguments(NativeMaintenance.ZstandardExtension)]
    public async Task BacksUpAndRestores(string extension)
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await SessionReader.TextAsync(session, $"{Setup}; {First}; {Second}");
        var backup = directory.File($"backup.dbrx{extension}");
        await File.WriteAllTextAsync(backup, "older backup");
        if (extension is NativeMaintenance.ZstandardExtension && !NativeMaintenance.HasZstandard)
        {
            await Assert.That(() => NativeMaintenance.BackUpAsync(session.Store, backup, null, CancellationToken.None)).Throws<NotSupportedException>();
            await Assert.That(await File.ReadAllTextAsync(backup)).IsEqualTo("older backup");
            return;
        }

        var steps = new List<string>();
        await NativeMaintenance.BackUpAsync(session.Store, backup, new StepProgress(steps.Add), CancellationToken.None);
        await Assert.That(steps).IsNotEmpty();
        var restored = directory.File("restored.dbrx");
        await NativeMaintenance.RestoreAsync(backup, restored, null, CancellationToken.None);
        await Assert.That(() => NativeMaintenance.RestoreAsync(backup, restored, null, CancellationToken.None)).Throws<IOException>().WithMessageContaining("already exists");
        await using var copy = await OpenAsync(restored, false);
        await Assert.That(await SessionReader.TextAsync(copy, Query)).IsEqualTo(Both);
        await Assert.That(Directory.GetFiles(directory.Path, "*.partial")).IsEmpty();
    }

    /// <summary>A canceled or damaged operation leaves no partial files, and a backup never replaces a database in use.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailuresLeaveNothingBehind()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(directory.File("source.dbrx"), true);
        _ = await SessionReader.TextAsync(session, $"{Setup}; {First}");
        var backup = directory.File("backup.dbrx");
        await Assert.That(() => NativeMaintenance.BackUpAsync(session.Store, backup, null, new(true))).Throws<OperationCanceledException>();
        await Assert.That(File.Exists(backup)).IsFalse();
        await Assert.That(() => NativeMaintenance.BackUpAsync(session.Store, session.Location, null, CancellationToken.None)).Throws<IOException>();
        await using (var other = await OpenAsync(directory.File("other.dbrx"), true))
        {
            _ = await SessionReader.TextAsync(other, Setup);
            await Assert.That(() => NativeMaintenance.BackUpAsync(session.Store, other.Location, null, CancellationToken.None)).Throws<IOException>().WithMessageContaining("Choose another file");
        }

        await File.WriteAllTextAsync(backup, "not a database");
        var restored = directory.File("restored.dbrx");
        await Assert.That(() => NativeMaintenance.RestoreAsync(backup, restored, null, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path, "restored*")).IsEmpty();
        await Assert.That(() => NativeMaintenance.VerifyAsync(backup, null, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Open and closed databases are verified and described.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VerifiesDatabase()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("verified.dbrx");
        await using (var session = await OpenAsync(path, true))
        {
            _ = await SessionReader.TextAsync(session, $"{Setup}; {First}; {Second}; CREATE SCHEMA k; CREATE TABLE k.empty (a INTEGER)");
            var open = await NativeMaintenance.VerifyAsync(session.Store, null, CancellationToken.None);
            await Assert.That(open.Path).IsEqualTo(path);
            await Assert.That(open.Version).IsEqualTo(session.Snapshot.Version);
        }

        var report = await NativeMaintenance.VerifyAsync(path, null, CancellationToken.None);
        await Assert.That(report.Tables[0]).IsEqualTo(new("k", "empty", 0));
        await Assert.That(report.Summary).EndsWith("has 2 tables and 2 rows.");
        await Assert.That(report.Segments).IsGreaterThan(0);
        await Assert.That(() => NativeMaintenance.VerifyAsync(directory.File("none.dbrx"), null, CancellationToken.None)).Throws<FileNotFoundException>();
    }

    /// <summary>Every version in the change log can be written to a new file until the log is merged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestoresEarlierVersion()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(directory.File("history.dbrx"), true);
        _ = await SessionReader.TextAsync(session, $"{Setup}; {First}");
        var wanted = session.Snapshot.Version;
        _ = await SessionReader.TextAsync(session, "DELETE FROM t");
        var versions = await NativeMaintenance.VersionsAsync(session.Location, CancellationToken.None);
        await Assert.That(versions[0].Version).IsEqualTo(session.Snapshot.Version);
        await Assert.That(versions[^1].IsBase).IsTrue();
        await Assert.That(versions[1].Version).IsEqualTo(wanted);
        var restored = directory.File("earlier.dbrx");
        await NativeMaintenance.RestoreVersionAsync(session.Store, wanted, restored, null, CancellationToken.None);
        await using (var earlier = await OpenAsync(restored, false))
        {
            await Assert.That(await SessionReader.TextAsync(earlier, Query)).IsEqualTo("1");
        }

        await Assert.That(await SessionReader.TextAsync(session, Query)).IsEqualTo(string.Empty);
        await NativeMaintenance.CheckpointAsync(session.Store, null, CancellationToken.None);
        await Assert.That(() => NativeMaintenance.RestoreVersionAsync(session.Store, wanted, directory.File("late.dbrx"), null, CancellationToken.None))
            .Throws<InvalidOperationException>().WithMessageContaining("no longer available");
    }

    /// <summary>A database opened read-only can be queried but never changed, whichever way the change is attempted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadOnlyDatabaseNeverChanges()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("readonly.dbrx");
        await using (var session = await OpenAsync(path, true))
        {
            _ = await SessionReader.TextAsync(session, $"{Setup}; {First}; {Second}");
        }

        var files = Directory.GetFiles(directory.Path, "*", SearchOption.AllDirectories).Length;
        await using (var session = await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { IsReadOnly = true }, CancellationToken.None))
        {
            await Assert.That(session.IsReadOnly).IsTrue();
            await Assert.That(session.CanImport).IsFalse();
            await using var channel = session.OpenChannel();
            await Assert.That(await ScriptReader.RunAsync(channel, $"{Query}; SET VARIABLE x = 5")).StartsWith(Both);
            foreach (var sql in new[]
                     {
                         "DELETE FROM t", "INSERT INTO t VALUES (3) RETURNING id", "CREATE TABLE x (a INTEGER)", "BEGIN; DELETE FROM t; COMMIT", "CHECKPOINT",
                         "PREPARE w AS DELETE FROM t; EXECUTE w",
                     })
            {
                await Assert.That(() => ScriptReader.RunAsync(channel, sql)).Throws<InvalidOperationException>().WithMessageContaining("read-only");
            }

            await Assert.That(() => session.BatchAsync("BEGIN; DELETE FROM t; COMMIT", CancellationToken.None).AsTask()).Throws<InvalidOperationException>();
            var schema = (await SessionReader.ItemsAsync(session, null))["main"];
            await Assert.That((await SessionReader.ItemsAsync(session, schema))["t"].IsReadOnly).IsTrue();
        }

        await Assert.That(Directory.GetFiles(directory.Path, "*", SearchOption.AllDirectories).Length).IsEqualTo(files);
    }

    /// <summary>The memory estimate grows with the file and its change log.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EstimatesMemory()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(directory.File("size.dbrx"), true);
        _ = await SessionReader.TextAsync(session, $"{Setup}; {First}");
        var estimate = OpenEstimate.For(session.Location);
        await Assert.That(estimate.Segments).IsGreaterThan(1);
        await Assert.That(estimate.SteadyBytes).IsGreaterThan(estimate.FileBytes + estimate.LogBytes);
        await Assert.That(estimate.PeakBytes).IsGreaterThan(estimate.SteadyBytes);
        await Assert.That(estimate.IsRisky).IsFalse();
        await Assert.That((estimate with { AvailableBytes = estimate.PeakBytes }).IsRisky).IsTrue();
    }

    /// <summary>Opens or creates a database.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="create">Whether it is new.</param>
    /// <returns>The session.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<NativeSession> OpenAsync(string path, bool create) => SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { Create = create }, CancellationToken.None);
}

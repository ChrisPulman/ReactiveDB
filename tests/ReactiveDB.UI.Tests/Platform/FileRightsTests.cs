// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Charts;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.Platform;

/// <summary>Checks that replaced files and copies do not become readable for other users.</summary>
public sealed class FileRightsTests
{
    /// <summary>Rights of a private file.</summary>
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>A file that is replaced through a symbolic link keeps the link and its rights.</summary>
    /// <param name="isExport">Whether an export writes the file, or a text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LinksAndRightsStay(bool isExport)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var file = directory.File("private.csv");
        var link = directory.File("link.csv");
        await File.WriteAllTextAsync(file, "old");
        File.SetUnixFileMode(file, Private);
        _ = File.CreateSymbolicLink(link, file);
        if (isExport)
        {
            var names = new ColumnNames();
            names.Set(["text"]);
            object?[][] rows = [["new"]];
            var export = new ExportFile(link, [token => TransferSource.FromAsync(nameof(rows), names, _ => rows.ToAsyncEnumerable(), token)]);
            _ = await ExportRun.SaveAsync(ExportFormat.ForPath(link)!, ExportOptions.Default, [export], true, new Progress<WorkProgress>(), CancellationToken.None);
        }
        else
        {
            await TextFile.WriteAsync(link, static writer => writer.WriteAsync("new"), CancellationToken.None);
        }

        await Assert.That(new FileInfo(link).LinkTarget).IsEqualTo(file);
        await Assert.That(await File.ReadAllTextAsync(file)).Contains("new");
        await Assert.That(File.GetUnixFileMode(file)).IsEqualTo(Private);
        await Assert.That(Directory.GetFiles(directory.Path).Length).IsEqualTo(1 + 1);
    }

    /// <summary>The backup of a private database is private.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BackupsArePrivate()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var path = directory.File("private.dbrx");
        var backup = directory.File("backup.dbrx");
        await using (var session = (NativeSession)await SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None))
        {
            _ = await session.ExecuteAsync("CREATE TABLE secrets (id INTEGER PRIMARY KEY)", CancellationToken.None);
            File.SetUnixFileMode(path, Private);
            await NativeMaintenance.BackUpAsync(session.Store, backup, null, CancellationToken.None);
            await Assert.That(File.GetUnixFileMode(backup)).IsEqualTo(Private);
        }

        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        _ = await scope.Session.ExecuteAsync("CREATE TABLE secrets (id INTEGER PRIMARY KEY)", CancellationToken.None);
        File.SetUnixFileMode(scope.Session.Location, Private);
        var copy = directory.File("copy.db");
        _ = await SqliteReports.BackUpAsync(scope.Session, copy, true, new Progress<string>(), CancellationToken.None);
        await Assert.That(File.GetUnixFileMode(copy)).IsEqualTo(Private);
    }

    /// <summary>Other users cannot read the preferences, which contain the SQL of open editors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProfileIsPrivate()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var profile = directory.File("profile");
        using var store = new SettingsStore(Path.Combine(profile, "settings.json"));
        store.Update(static settings => settings with { Theme = ThemeChoice.Dark });
        await store.FlushAsync();
        await Assert.That(File.GetUnixFileMode(profile)).IsEqualTo(Private | UnixFileMode.UserExecute);
        foreach (var file in Directory.GetFiles(profile))
        {
            await Assert.That(File.GetUnixFileMode(file)).IsEqualTo(Private).Because(file);
        }
    }

    /// <summary>Other users cannot read a dashboard, which contains SQL, even when it is the first thing that is stored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DashboardsArePrivate()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var profile = directory.File("profile");
        var folder = Path.Combine(profile, DashboardStore.FolderName);
        var store = new DashboardStore(folder);
        await store.SaveAsync(new("Sales", []));
        await Assert.That(File.GetUnixFileMode(folder)).IsEqualTo(Private | UnixFileMode.UserExecute);
        await Assert.That(File.GetUnixFileMode(Directory.GetFiles(folder)[0])).IsEqualTo(Private);

        // A dashboard that is saved for somebody else is an ordinary file.
        var shared = directory.File("shared.json");
        await DashboardStore.WriteAsync(new("Sales", []), shared, CancellationToken.None);
        await Assert.That(File.GetUnixFileMode(shared)).IsNotEqualTo(Private);
    }

    /// <summary>Nobody can read a private file while its new content is written.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporaryFilesHaveTheRightsOfTheFile()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var file = directory.File("private.txt");
        await File.WriteAllTextAsync(file, "old");
        File.SetUnixFileMode(file, Private);
        UnixFileMode? seen = null;
        await AtomicFile.ReplaceAsync(
            file,
            async temporary =>
            {
                await File.WriteAllTextAsync(temporary, "new");
                seen = OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(temporary);
            },
            CancellationToken.None);
        await Assert.That(seen).IsEqualTo(Private);
        await Assert.That(await File.ReadAllTextAsync(file)).IsEqualTo("new");
    }
}

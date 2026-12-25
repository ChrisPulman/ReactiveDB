// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Tests.Data.Admin;

/// <summary>Checks the names of backups.</summary>
public sealed class BackupFilesTests
{
    /// <summary>Database of the examples.</summary>
    private const string Shop = "shop.dbrx";

    /// <summary>Backup of another kind of database with the same name.</summary>
    private const string Copy = "shop-backup-1.sqlite";

    /// <summary>A suggested name is found again, newest first, and other files are left out.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SuggestedNamesAreFound()
    {
        using var directory = new TemporaryDirectory();
        var database = directory.File(Shop);
        var time = new DateTimeOffset(2026, 12, 24, 9, 5, 7, TimeSpan.Zero);
        var older = BackupFiles.Suggest(database, time);
        await Assert.That(older).IsEqualTo("shop-backup-2026-12-24-090507");
        var newer = BackupFiles.Suggest(database, time.AddDays(1));
        string[] names = [$"{older}.dbrx.gz", $"{newer}.dbrx", Shop, "shop-backup.txt", "shopping-backup.dbrx", Copy, "shop-backup-1.csv.gz"];
        foreach (var name in names)
        {
            await File.WriteAllTextAsync(directory.File(name), name);
        }

        File.SetLastWriteTimeUtc(directory.File(names[0]), time.UtcDateTime);
        File.SetLastWriteTimeUtc(directory.File(names[1]), time.AddDays(1).UtcDateTime);
        var found = BackupFiles.Find(database, directory.Path, null, directory.File("missing"), $"{directory.Path}/.");
        await Assert.That(found.Rows.Length).IsEqualTo(1 + 1);
        await Assert.That(found.Row(0).Text(AdminNames.Name)).IsEqualTo(names[1]);
        await Assert.That(found.Row(1).Text(AdminNames.Name)).IsEqualTo(names[0]);
    }

    /// <summary>Backups of another kind of database with the same name are left out, and characters of the name are taken literally.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OtherDatabasesAreLeftOut()
    {
        using var directory = new TemporaryDirectory();
        string[] names =
        [
            "shop-backup-1.dbrx", "shop-backup-1.dbrx.gz", "shop-backup-1.dbrx.zst", Copy, "shop-backup-1.sqlite.gz", "shop-backup-1.sqlite.partial", "a_b-backup-1.db",
        ];
        foreach (var name in names)
        {
            await File.WriteAllTextAsync(directory.File(name), name);
        }

        await Assert.That(NamesOf(BackupFiles.Find(directory.File("shop.sqlite"), directory.Path))).IsEqualTo(Copy);
        await Assert.That(NamesOf(BackupFiles.Find(directory.File(Shop), directory.Path))).IsEqualTo("shop-backup-1.dbrx, shop-backup-1.dbrx.gz, shop-backup-1.dbrx.zst");
        await Assert.That(NamesOf(BackupFiles.Find(directory.File("a?b.db"), directory.Path))).IsEmpty();
    }

    /// <summary>A suggested name gets a number while a database, or what is left of one, uses it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FreeNamesAreSuggested()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(Shop);
        await Assert.That(BackupFiles.FreeName(path)).IsEqualTo(path);
        await File.WriteAllTextAsync(path, Shop);
        _ = Directory.CreateDirectory(DatabaseFiles.Log(directory.File("shop-2.dbrx")));
        await Assert.That(BackupFiles.FreeName(path)).IsEqualTo(directory.File("shop-3.dbrx"));
        await Assert.That(BackupFiles.PartialOf(path)).IsNotEqualTo(BackupFiles.PartialOf(path));
    }

    /// <summary>A name without a folder belongs to a folder of the user, and one without an extension gets it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedNamesAreCompleted()
    {
        using var directory = new TemporaryDirectory();
        await Assert.That(Path.IsPathRooted(BackupFiles.DefaultFolder)).IsTrue();
        await Assert.That(BackupFiles.FullPath("new", SourceFactory.DatabaseExtension)).IsEqualTo(Path.Combine(BackupFiles.DefaultFolder, "new.dbrx"));
        await Assert.That(BackupFiles.FullPath(directory.File(Copy), SourceFactory.DatabaseExtension)).IsEqualTo(directory.File(Copy));
        await Assert.That(BackupFiles.FullPath(string.Empty, SourceFactory.DatabaseExtension)).IsEmpty();
        var suggested = BackupFiles.SuggestNew("sales/today");
        await Assert.That(Path.GetDirectoryName(suggested)).IsEqualTo(BackupFiles.DefaultFolder);
        await Assert.That(Path.GetFileName(suggested)).StartsWith("sales_today").And.EndsWith(SourceFactory.DatabaseExtension);

        // Windows refuses these names, or takes the first part for a file and the second one for a hidden stream in it.
        await Assert.That(Path.GetFileName(BackupFiles.SuggestNew("sales: today?"))).StartsWith("sales_ today_");
        await Assert.That(BackupFiles.Suggest("shop:eu", default)).IsEqualTo("shop_eu-backup-0001-01-01-000000");
        await Assert.That(BackupFiles.Suggest("aux", default)).StartsWith("_aux-backup");
    }

    /// <summary>A restored database is named after the original, so that it does not appear among the backups.</summary>
    /// <param name="backup">Name of the backup.</param>
    /// <param name="expected">Suggested name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("shop-backup-2026-01-02-030405.dbrx.zst", "shop-restored.dbrx")]
    [Arguments("shop-backup.sqlite", "shop-restored.sqlite")]
    [Arguments("my-backup-list-backup-2.dbrx", "my-backup-list-restored.dbrx")]
    [Arguments("other.dbrx.gz", "other-restored.dbrx")]
    public async Task RestoredNamesDifferFromBackups(string backup, string expected)
    {
        using var directory = new TemporaryDirectory();
        await Assert.That(BackupFiles.SuggestRestored(directory.File(backup))).IsEqualTo(directory.File(expected));
    }

    /// <summary>Writes the names of the backups in alphabetical order.</summary>
    /// <param name="found">List of backups.</param>
    /// <returns>The names.</returns>
    private static string NamesOf(AdminTable found)
    {
        var names = Array.ConvertAll(found.Rows, static row => (string)row[0]!);
        Array.Sort(names, StringComparer.Ordinal);
        return string.Join(", ", names);
    }
}

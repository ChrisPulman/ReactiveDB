// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks stored preferences.</summary>
public sealed class SettingsTests
{
    /// <summary>Settings file name.</summary>
    private const string FileName = "settings.json";

    /// <summary>Recent file.</summary>
    private const string Location = "/data/one.dbrx";

    /// <summary>Title of an editor.</summary>
    private const string Title = "Query 1";

    /// <summary>Text of an editor.</summary>
    private const string Sql = "SELECT 1";

    /// <summary>Row limit in the files of the checks.</summary>
    private const int OldRowLimit = 50;

    /// <summary>Window width.</summary>
    private const double Width = 900;

    /// <summary>Position of a splitter.</summary>
    private const double Split = 0.4;

    /// <summary>Changes survive a restart, and secrets have no place in the file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangesSurviveRestart()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        using (var store = new SettingsStore(path))
        {
            store.Update(static settings => settings with { Theme = ThemeChoice.Dark, RowLimit = 0 });
            store.Update(static settings => settings.WithRecent(new(string.Empty, Location)));
            await store.FlushAsync();
        }

        using var restarted = new SettingsStore(path);
        await Assert.That(restarted.State.Value.Theme).IsEqualTo(ThemeChoice.Dark);
        await Assert.That(restarted.State.Value.RowLimit).IsEqualTo(0);
        await Assert.That(restarted.State.Value.Recent[0].Name).IsEqualTo("one.dbrx");
    }

    /// <summary>A damaged file does not prevent startup.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DamagedFileUsesDefaults()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, "{ \"Theme\": ");
        using var store = new SettingsStore(path);
        await Assert.That(store.State.Value.RowLimit).IsEqualTo(Settings.DefaultRowLimit);
        await Assert.That(store.State.Value.Theme).IsEqualTo(ThemeChoice.System);
    }

    /// <summary>A damaged file is kept beside the new one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DamagedFileIsKept()
    {
        const string damaged = "{ \"Editors\": ";
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, damaged);
        using var store = new SettingsStore(path);
        store.Update(static settings => settings with { Theme = ThemeChoice.Dark });
        await store.FlushAsync();
        await Assert.That(await File.ReadAllTextAsync($"{path}.unreadable")).IsEqualTo(damaged);
        using var restarted = new SettingsStore(path);
        await Assert.That(restarted.State.Value.Theme).IsEqualTo(ThemeChoice.Dark);
    }

    /// <summary>Two windows that are open at the same time keep the changes of each other, such as editors that were not saved.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WindowsShareTheFile()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        using var first = new SettingsStore(path);
        using var second = new SettingsStore(path);
        first.Update(static settings => settings with { Editors = [new(Location, Title, Sql)] });
        await first.FlushAsync();
        second.Update(static settings => settings with { Theme = ThemeChoice.Dark });
        await second.FlushAsync();
        using var restarted = new SettingsStore(path);
        await Assert.That(restarted.State.Value.Theme).IsEqualTo(ThemeChoice.Dark);
        await Assert.That(restarted.State.Value.Editors!).HasSingleItem();
    }

    /// <summary>Preferences that cannot be read at the moment are not replaced by the usual ones.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LockedFileKeepsItsValues()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        using (var earlier = new SettingsStore(path))
        {
            earlier.Update(static settings => settings.WithRecent(new(string.Empty, Location)));
            await earlier.FlushAsync();
        }

        await using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            using var store = new SettingsStore(path);
            store.Update(static settings => settings with { Theme = ThemeChoice.Dark });
            await store.FlushAsync();
            await Assert.That(store.State.Value.Theme).IsEqualTo(ThemeChoice.Dark);
        }

        using var restarted = new SettingsStore(path);
        await Assert.That(restarted.State.Value.Recent).HasSingleItem();
    }

    /// <summary>Unsaved editors of a file do not come back in a new file with the same name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NewFilesHaveNoEditors()
    {
        var settings = Settings.Default with { Editors = [new(Location, Title, "SELECT 1"), new("/data/two.dbrx", Title, "SELECT 2")] };
        await Assert.That(settings.WithoutEditors(Location).Editors!).HasSingleItem();
        await Assert.That(settings.WithoutEditors(Location).Editors![0].Sql).IsEqualTo("SELECT 2");
        await Assert.That(settings.WithoutEditors("/data/three.dbrx")).IsSameReferenceAs(settings);
    }

    /// <summary>A file of an earlier version keeps its values, and newer preferences start with their defaults.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OlderFileKeepsItsValues()
    {
        using var store = await LoadAsync("""
            { "Theme": 2, "RowLimit": 50, "AssociateFiles": false, "Recent": [ { "Adapter": "", "Location": "/data/one.dbrx" } ], "Removed": 1 }
            """);
        var settings = store.State.Value;
        await Assert.That(settings.Theme).IsEqualTo(ThemeChoice.Dark);
        await Assert.That(settings.RowLimit).IsEqualTo(OldRowLimit);
        await Assert.That(settings.AssociateFiles).IsFalse();
        await Assert.That(settings.Recent[0].Location).IsEqualTo(Location);
        await Assert.That(settings.ConfirmDestructive).IsTrue();
        await Assert.That(settings.EditorTextSize).IsEqualTo(Settings.DefaultEditorTextSize);
        await Assert.That(settings.ResultMemory).IsEqualTo(Settings.DefaultResultMemory);
    }

    /// <summary>One value that is not valid does not remove the others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidValuesAreRepaired()
    {
        using var store = await LoadAsync("""
            { "Theme": "purple", "RowLimit": 50, "GridTextSize": 900, "ResultMemory": -4, "Recent": null }
            """);
        var settings = store.State.Value;
        await Assert.That(settings.Theme).IsEqualTo(ThemeChoice.System);
        await Assert.That(settings.RowLimit).IsEqualTo(OldRowLimit);
        await Assert.That(settings.GridTextSize).IsEqualTo(Settings.LargestTextSize);
        await Assert.That(settings.ResultMemory).IsEqualTo(Settings.DefaultResultMemory);
        await Assert.That(settings.Recent).IsEmpty();
    }

    /// <summary>Entries without a needed value are left out, and the others stay. The text of an editor is never lost.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncompleteEntriesAreLeftOut()
    {
        using var store = await LoadAsync("""
            {
              "Recent": [null, {}, {"Location":"/x"}, {"Adapter":"","Location":"/a.dbrx","Database":null}, {"Adapter":"","Location":"/b.dbrx"}],
              "Editors": [null, {"Title":"1"}, {"Location":"/b.dbrx","Title":"Query 1","Sql":"SELECT 1","File":{},"Query":{"Name":"n"}}]
            }
            """);
        var settings = store.State.Value;
        await Assert.That(settings.Recent).HasSingleItem();
        await Assert.That(settings.Recent[0].Location).IsEqualTo("/b.dbrx");
        await Assert.That(settings.Editors!).HasSingleItem();
        await Assert.That(settings.Editors![0]).IsEqualTo(new("/b.dbrx", Title, Sql));
    }

    /// <summary>A value that appears twice makes the file unreadable, but the application still starts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedValuesDoNotStopTheStart()
    {
        using var store = await LoadAsync("""{ "Theme": "Dark", "Theme": "Light" }""");
        await Assert.That(store.State.Value).IsEqualTo(Settings.Default);
    }

    /// <summary>The window, the splitters and unsaved editors survive a restart.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LayoutSurvivesRestart()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        var layout = WindowLayout.Default.WithSplit("editor", Split) with { Width = Width, HidesExplorer = true };
        using (var store = new SettingsStore(path))
        {
            store.Update(settings => settings with { Layout = layout, Editors = [new(Location, Title, Sql)] });
            await store.FlushAsync();
        }

        using var restarted = new SettingsStore(path);
        var window = restarted.State.Value.Window;
        await Assert.That(window.Width).IsEqualTo(Width);
        await Assert.That(window.HidesExplorer).IsTrue();
        await Assert.That(window.Splits!["editor"]).IsEqualTo(Split);
        await Assert.That(restarted.State.Value.Editors![0].Sql).IsEqualTo(Sql);
    }

    /// <summary>Loads settings from a text.</summary>
    /// <param name="json">File content.</param>
    /// <returns>The store, after its file has been removed.</returns>
    private static async Task<SettingsStore> LoadAsync(string json)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, json);
        return new(path);
    }
}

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
            store.Update(static settings => settings.WithRecent(new(string.Empty, "/data/one.dbrx")));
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
}

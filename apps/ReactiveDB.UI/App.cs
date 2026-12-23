// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI;

/// <summary>The desktop application. All interface elements are created in code so that Native AOT needs no XAML runtime.</summary>
internal sealed class App : Application
{
    /// <summary>Gets the preferences, which drive the active theme.</summary>
    internal SettingsStore? Settings { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        Resources.MergedDictionaries.Add(Palette.Create());
        Styles.Add(new FluentTheme
        {
            DensityStyle = DensityStyle.Compact,
            Palettes = { [ThemeVariant.Light] = new() { Accent = Palette.LightAccent }, [ThemeVariant.Dark] = new() { Accent = Palette.DarkAccent } },
        });
    }

    /// <inheritdoc/>
    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Follow(new(SettingsStore.DefaultPath));
            var view = MainView.Create(Settings!);
            desktop.MainWindow = MainWindow.Create(view);
            desktop.MainWindow.Opened += (_, _) => Start(view, desktop.Args ?? []);
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            Follow(new(SettingsStore.DefaultPath));
            single.MainView = MainView.Create(Settings!);
        }
    }

    /// <summary>Applies the selected theme now and after every change.</summary>
    /// <param name="settings">Preferences.</param>
    internal void Follow(SettingsStore settings)
    {
        Settings = settings;
        _ = settings.State.Subscribe(current => RequestedThemeVariant = current.Theme switch
        {
            ThemeChoice.Light => ThemeVariant.Light,
            ThemeChoice.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        });
    }

    /// <summary>Completes startup without delaying the first frame.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="paths">Command line paths.</param>
    /// <returns>Completion of startup.</returns>
    private static async Task StartAsync(MainView view, string[] paths)
    {
        await view.Actions.RegisterFilesAsync();
        await view.Actions.OpenPathsAsync(paths);
    }

    /// <summary>Opens documents sent by macOS.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="e">Activation.</param>
    private static void Open(MainView view, ActivatedEventArgs e)
    {
        if (e is not FileActivatedEventArgs { Files: { } files })
        {
            return;
        }

        var paths = new List<string>(files.Count);
        foreach (var file in files)
        {
            if (file.TryGetLocalPath() is { } path)
            {
                paths.Add(path);
            }
        }

        _ = view.Actions.OpenPathsAsync(paths);
    }

    /// <summary>Opens requested files and registers the file type after the window appears.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="paths">Command line paths.</param>
    private void Start(MainView view, string[] paths)
    {
        if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
        {
            activatable.Activated += (_, e) => Open(view, e);
        }

        _ = StartAsync(view, paths);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI;

/// <summary>The desktop application. All interface elements are created in code so that Native AOT needs no XAML runtime.</summary>
internal sealed class App : Application
{
    /// <summary>First argument that opens files in a new window although the application is already running.</summary>
    private const string NewWindow = "--new-window";

    /// <summary>Entry for the settings in the menu that macOS shows for the application at the top of the screen. Other systems have no such menu.</summary>
    private readonly NativeMenuItem _settingsItem = new("Settings…");

    /// <summary>Gets the preferences, which drive the active theme.</summary>
    internal SettingsStore? Settings { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        // Without a name and a menu, macOS shows "Hide Application" and "About Avalonia".
        Name = "ReactiveDB";
        NativeMenu.SetMenu(this, new() { _settingsItem });
        Resources.MergedDictionaries.Add(Palette.Create());
        Styles.Add(new FluentTheme
        {
            DensityStyle = DensityStyle.Compact,
            Palettes = { [ThemeVariant.Light] = new() { Accent = Palette.LightAccent }, [ThemeVariant.Dark] = new() { Accent = Palette.DarkAccent } },
        });
        Styles.Add(AppStyles.Create());
        AppStyles.AlignChoices(Resources);
        MenuKeys.Register();
    }

    /// <inheritdoc/>
    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // A shortcut without a file can pass an empty argument, which is not a path.
            var arguments = Array.FindAll(desktop.Args ?? [], static argument => argument.Length != 0);
            if (arguments is [NewWindow, .. var paths])
            {
                desktop.MainWindow = CreateWindow(desktop, paths);
            }
            else if (arguments.Length == 0)
            {
                desktop.MainWindow = CreateWindow(desktop, arguments);
            }
            else
            {
                _ = HandOverAsync(desktop, arguments);
            }
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            Follow(new(SettingsStore.DefaultPath));
            single.MainView = MainView.Create(Settings!);
        }
    }

    /// <summary>Applies the selected theme and text sizes now and after every change.</summary>
    /// <param name="settings">Preferences.</param>
    internal void Follow(SettingsStore settings)
    {
        Settings = settings;
        _ = settings.State.Subscribe(current =>
        {
            TextSizes.Apply(Resources, current);
            RequestedThemeVariant = current.Theme switch
            {
                ThemeChoice.Light => ThemeVariant.Light,
                ThemeChoice.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
        });
    }

    /// <summary>Completes startup without delaying the first frame.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="paths">Command line paths.</param>
    /// <returns>Completion of startup.</returns>
    private static async Task StartAsync(MainView view, string[] paths)
    {
        _ = Task.Run(static () => ResultStorage.RemoveLeftovers(ResultStorage.DefaultDirectory));
        await PreferencesFeature.RegisterFilesAsync(view.Shell);
        await view.Shell.Sources.OpenPathsAsync(paths);
    }

    /// <summary>Shows the settings, unless a question must be answered first.</summary>
    /// <param name="shell">Shared parts of the application.</param>
    private static void ShowSettings(AppShell shell)
    {
        if (!shell.Dialogs.IsOpen)
        {
            _ = shell.Commands.RunAsync(CommandIds.Settings);
        }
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

        _ = view.Shell.Sources.OpenPathsAsync(paths);
    }

    /// <summary>Opens files in the application that is already running, or here when there is none.</summary>
    /// <param name="desktop">Desktop lifetime.</param>
    /// <param name="arguments">Paths on the command line, which are relative to the folder of this start.</param>
    /// <returns>Completion after the files were handed over or the window was opened.</returns>
    private async Task HandOverAsync(IClassicDesktopStyleApplicationLifetime desktop, string[] arguments)
    {
        var paths = Array.ConvertAll(arguments, Path.GetFullPath);
        if (await new RunningInstance(SettingsStore.DefaultPath).TryHandOverAsync(paths))
        {
            // A quick answer can arrive before the loop of the application starts, which fails when it was already ended.
            Dispatcher.UIThread.Post(static state => ((IClassicDesktopStyleApplicationLifetime)state!).Shutdown(), desktop);
            return;
        }

        desktop.MainWindow = CreateWindow(desktop, paths);
        desktop.MainWindow.Show();
    }

    /// <summary>Creates the main window.</summary>
    /// <param name="desktop">Desktop lifetime.</param>
    /// <param name="paths">Paths to open.</param>
    /// <returns>The window, which is not visible yet.</returns>
    private MainWindow CreateWindow(IClassicDesktopStyleApplicationLifetime desktop, string[] paths)
    {
        Follow(new(SettingsStore.DefaultPath));
        var view = MainView.Create(Settings!);
        var window = MainWindow.Create(view);
        window.Guard(desktop);
        _settingsItem.Click += (_, _) => ShowSettings(view.Shell);
        var faults = new Faults(view.Shell.Work, TimeProvider.System);
        Dispatcher.UIThread.UnhandledException += (_, e) => e.Handled = faults.Report(e.Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            Dispatcher.UIThread.Post(
                static state =>
                {
                    var (reports, error) = ((Faults Reports, Exception Error))state!;
                    reports.ReportIgnored(error);
                },
                (faults, e.Exception.InnerException ?? e.Exception));
        };
        window.Opened += (_, _) => Start(view, window, paths);
        return window;
    }

    /// <summary>Opens requested files and registers the file type after the window appears.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="window">Main window.</param>
    /// <param name="paths">Command line paths.</param>
    private void Start(MainView view, MainWindow window, string[] paths)
    {
        if (this.TryGetFeature<IActivatableLifetime>() is { } activatable)
        {
            activatable.Activated += (_, e) => Open(view, e);
        }

        _ = StartAsync(view, paths);
        _ = OtherStarts.ListenAsync(view.Shell, window);
    }
}

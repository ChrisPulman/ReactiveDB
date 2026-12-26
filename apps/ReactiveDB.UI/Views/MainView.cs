// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>The complete interface, hosted by a window or by a single-view platform.</summary>
internal sealed class MainView : UserControl, IAsyncDisposable
{
    /// <summary>Smallest height of a window whose empty status bar keeps its place.</summary>
    private const double RoomyHeight = 480;

    /// <summary>Child controls with subscriptions.</summary>
    private readonly List<IDisposable> _owned = [];

    /// <summary>Window that delivers keys, also when nothing has the keyboard.</summary>
    private TopLevel? _keys;

    /// <summary>Tells the steps of the user apart, or null outside a window.</summary>
    private StepWatch? _watch;

    /// <summary>Initializes a new instance of the <see cref="MainView"/> class.</summary>
    /// <param name="shell">Application.</param>
    private MainView(AppShell shell) => Shell = shell;

    /// <summary>Gets the application.</summary>
    internal AppShell Shell { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Shell.DisposeAsync();
        foreach (var child in _owned)
        {
            child.Dispose();
        }
    }

    /// <summary>Creates the interface.</summary>
    /// <param name="settings">Preferences.</param>
    /// <returns>The view.</returns>
    internal static MainView Create(SettingsStore settings)
    {
        var shell = AppShell.Create(settings);
        var view = new MainView(shell);
        var bar = ShellBar.Create(shell);
        var body = ShellBody.Create(shell);
        var status = StatusBar.Create(shell.Work, text => _ = shell.Dialogs.MessageAsync("Details", text), shell.Pages.FocusCurrent);
        view._owned.AddRange([bar, body, status]);
        view.SizeChanged += (_, e) => status.KeepsPlace = e.NewSize.Height >= RoomyHeight;
        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(bar, Dock.Top));
        layout.Children.Add(Build.Docked(status, Dock.Bottom));
        layout.Children.Add(body);
        var root = new Panel();
        root.Children.AddRange([layout, shell.Dialogs]);
        view.Content = root;
        shell.Dialogs.Behind = layout;
        shell.Explorer.AddHandler(GotFocusEvent, (_, _) => shell.UsesExplorer = true, handledEventsToo: true);
        shell.Pages.AddHandler(GotFocusEvent, (_, _) => shell.UsesExplorer = shell.Pages.Current is null, handledEventsToo: true);
        ReturnKeyboard(shell);

        // An entry that kept the keyboard while the pages changed does not receive it again when it is pressed.
        shell.Explorer.AddHandler(PointerPressedEvent, (_, _) => shell.UsesExplorer |= shell.Explorer.IsKeyboardFocusWithin, RoutingStrategies.Tunnel, true);
        layout.AddHandler(GotFocusEvent, (_, _) => shell.Dialogs.KeepKeyboard(), handledEventsToo: true);
        view.AcceptFiles();
        Presence.Watch(view);
        _ = Build.Paint(view, ForegroundProperty, Palette.Text);
        return Build.Paint(view, BackgroundProperty, Palette.Chrome);
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _keys = TopLevel.GetTopLevel(this);
        _keys?.AddHandler(KeyDownEvent, OnFirstKey, RoutingStrategies.Tunnel);
        _keys?.AddHandler(KeyDownEvent, OnLastKey, RoutingStrategies.Bubble);
        _watch = _keys is null ? null : StepWatch.Start(_keys, Shell.Steps);
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _keys?.RemoveHandler(KeyDownEvent, OnFirstKey);
        _keys?.RemoveHandler(KeyDownEvent, OnLastKey);
        _watch?.Dispose();
        (_keys, _watch) = (null, null);
    }

    /// <summary>Decides where the keyboard goes after a dialog when the control that had it is gone: to the part of the window that had it.</summary>
    /// <param name="shell">Application.</param>
    private static void ReturnKeyboard(AppShell shell)
    {
        var isInExplorer = false;
        shell.Explorer.AddHandler(GotFocusEvent, (_, _) => isInExplorer = true, handledEventsToo: true);
        shell.Pages.AddHandler(GotFocusEvent, (_, _) => isInExplorer = false, handledEventsToo: true);
        shell.Dialogs.FocusFallback = () =>
        {
            if (!isInExplorer || !shell.Explorer.FocusList())
            {
                shell.Pages.FocusCurrent();
            }
        };
    }

    /// <summary>Handles keys that work everywhere, before the focused control sees them.</summary>
    /// <param name="sender">Window.</param>
    /// <param name="e">Key details.</param>
    private void OnFirstKey(object? sender, KeyEventArgs e)
    {
        Tips.Close(_keys);

        // Shortcuts must not change the view behind a dialog.
        e.Handled = Shell.Dialogs.IsOpen ? Shell.Dialogs.Recover(e.Key) : Shell.Commands.HandleKey(e.Key, e.KeyModifiers, true);
    }

    /// <summary>Handles keys that the focused control did not use.</summary>
    /// <param name="sender">Window.</param>
    /// <param name="e">Key details.</param>
    private void OnLastKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled || Shell.Dialogs.IsOpen)
        {
            return;
        }

        var page = Shell.UsesExplorer && e.Key is not Key.Escape ? null : Shell.Pages.Current;
        e.Handled = page?.HandleKey(e.Key, e.KeyModifiers) is true || Shell.Commands.HandleKey(e.Key, e.KeyModifiers, false);
    }

    /// <summary>Opens files dropped anywhere on the view.</summary>
    private void AcceptFiles()
    {
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, static (_, e) => e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None);
        DragDrop.AddDropHandler(this, (_, e) =>
        {
            var paths = new List<string>();
            foreach (var item in e.DataTransfer.TryGetFiles() ?? [])
            {
                if (item.TryGetLocalPath() is { } path)
                {
                    paths.Add(path);
                }
            }

            _ = OpenAsync(paths);
        });
    }

    /// <summary>Opens dropped files, which is a step of the user like a click.</summary>
    /// <param name="paths">Local paths.</param>
    /// <returns>Completion of opening.</returns>
    private async Task OpenAsync(List<string> paths)
    {
        Shell.Steps.Count();
        Shell.Steps.Enter();
        await (Shell.DropFiles?.Invoke(paths) ?? Shell.Sources.OpenPathsAsync(paths));
    }
}

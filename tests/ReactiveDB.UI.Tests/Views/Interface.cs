// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Runs interface checks on one shared headless thread.</summary>
internal static class Interface
{
    /// <summary>Longest wait for background work.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Longest check. One that waits for a dialog which nobody answers would never end.</summary>
    private static readonly TimeSpan CheckLimit = TimeSpan.FromMinutes(5);

    /// <summary>Time between condition checks.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(10);

    /// <summary>Headless application.</summary>
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(static () => HeadlessUnitTestSession.StartNew(typeof(TestApplication)));

    /// <summary>Runs a check in a new window with temporary preferences.</summary>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(Func<App, MainView, Task> check) => RunAsync(static settings => settings, check);

    /// <summary>Runs a check in a new window with temporary preferences.</summary>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(Func<MainView, Task> check) => RunAsync(static settings => settings, (_, view) => check(view));

    /// <summary>Runs a check in a new window that starts with some preferences.</summary>
    /// <param name="change">Changes the default preferences.</param>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(Func<Settings, Settings> change, Func<App, MainView, Task> check) => Session.Value.Dispatch(
        async () =>
        {
            using var settings = new SettingsStore(null);
            settings.Update(change);
            var application = (App)Application.Current!;
            application.Follow(settings);
            var view = MainView.Create(settings);
            var window = MainWindow.Create(view);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                await check(application, view).WaitAsync(CheckLimit);
            }
            catch (TimeoutException error)
            {
                throw new TimeoutException($"The check did not end. The window shows: {Texts(view)}", error);
            }
            catch (OperationCanceledException error)
            {
                throw new OperationCanceledException($"{error.Message} The window shows: {Texts(view)}", error);
            }
            finally
            {
                await view.DisposeAsync();
                window.Content = null;
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        },
        CancellationToken.None);

    /// <summary>Runs a check in a new window with a directory that is removed after the window has closed its files.</summary>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task RunWithFilesAsync(Func<MainView, TemporaryDirectory, Task> check)
    {
        using var directory = new TemporaryDirectory();
        await RunAsync(view => check(view, directory));
    }

    /// <summary>Waits for a condition while the interface keeps running.</summary>
    /// <param name="condition">Expected state.</param>
    /// <param name="text">Source text of the condition, which a failure names.</param>
    /// <returns>Completion when the state is reached.</returns>
    /// <exception cref="OperationCanceledException">The state is not reached in time.</exception>
    internal static async Task UntilAsync(Func<bool> condition, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string text = "")
    {
        using var limit = new CancellationTokenSource(Limit);
        using var timer = new PeriodicTimer(Interval);
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition())
            {
                return;
            }

            try
            {
                _ = await timer.WaitForNextTickAsync(limit.Token);
            }
            catch (OperationCanceledException error)
            {
                throw new OperationCanceledException($"This did not happen in {Limit.TotalSeconds:N0} seconds: {text}", error);
            }
        }
    }

    /// <summary>Lets the user continue with something else at the moment when an operation starts, however fast it is.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="activity">First words of the operation.</param>
    /// <returns>Subscription, which ends this.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IDisposable ContinueDuring(AppShell shell, string activity) => shell.Work.Items.Subscribe(items =>
    {
        if (items is [.., var item] && item.Text.StartsWith(activity, StringComparison.Ordinal))
        {
            shell.Steps.Count();
        }
    });

    /// <summary>Lets the user continue with something else as soon as no dialog is open.</summary>
    /// <param name="shell">Application.</param>
    internal static void ContinueAfterDialogs(AppShell shell) => shell.Dialogs.Children.CollectionChanged += (_, _) => shell.Steps.Count();

    /// <summary>Runs work for which the user has asked before continuing with something else.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="work">Work that has taken a while.</param>
    /// <returns>Completion of the work.</returns>
    internal static async Task LateAsync(AppShell shell, Func<Task> work)
    {
        shell.Steps.Begin();
        shell.Steps.Count();
        await work();
    }

    /// <summary>Waits until the application reports a text, which can follow the change that it describes.</summary>
    /// <param name="work">Reports of the application.</param>
    /// <param name="text">Expected part of the report.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task ReportsAsync(WorkTracker work, string text)
    {
        try
        {
            await UntilAsync(() => work.Latest.Value.Text.Contains(text, StringComparison.Ordinal));
        }
        catch (OperationCanceledException)
        {
            // The next check shows what was reported instead.
        }

        await Assert.That(work.Latest.Value.Text).Contains(text);
    }

    /// <summary>Finds the first control of a type.</summary>
    /// <typeparam name="T">Control type.</typeparam>
    /// <param name="root">Search root.</param>
    /// <param name="matches">Additional condition.</param>
    /// <returns>The control.</returns>
    /// <exception cref="InvalidOperationException">No control matches.</exception>
    internal static T Find<T>(Visual root, Func<T, bool>? matches = null)
        where T : class
    {
        Dispatcher.UIThread.RunJobs();
        foreach (var visual in root.GetVisualDescendants())
        {
            if (visual is T control && (matches is null || matches(control)))
            {
                return control;
            }
        }

        throw new InvalidOperationException($"No {typeof(T).Name} is visible.");
    }

    /// <summary>Presses and releases a key without moving the keyboard to a control first.</summary>
    /// <param name="view">Control in the window.</param>
    /// <param name="key">Key.</param>
    /// <param name="modifiers">Held keys.</param>
    internal static void Press(Visual view, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var window = TopLevel.GetTopLevel(view)!;
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Types text into the control that has the keyboard.</summary>
    /// <param name="view">Control in the window.</param>
    /// <param name="text">Text.</param>
    internal static void Type(Visual view, string text)
    {
        TopLevel.GetTopLevel(view)!.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Finishes everything that waits for the interface, and draws the windows.</summary>
    internal static void Draw()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Clicks the center of a control.</summary>
    /// <param name="control">Visible control.</param>
    /// <param name="button">Mouse button.</param>
    /// <param name="count">Number of clicks.</param>
    internal static void Click(Control control, MouseButton button = MouseButton.Left, int count = 1)
    {
        // A press draws the window before anything else. A list that was just read would then move the control away from the place that was measured.
        Draw();
        ClickAtCenter(control, button, count);
    }

    /// <summary>Clicks a button with a text or an accessible name.</summary>
    /// <param name="root">Search root.</param>
    /// <param name="name">Text or name.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Click(Visual root, string name) => Click(Find<Button>(root, button => NameOf(button) == name && button.IsEffectivelyVisible));

    /// <summary>Waits until a named button can receive input, then clicks it.</summary>
    /// <param name="root">Search root.</param>
    /// <param name="name">Text or accessible name.</param>
    /// <returns>Completion of the click.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task ClickWhenReadyAsync(Visual root, string name) =>
        UntilAsync(
            () =>
            {
                Draw();
                foreach (var visual in root.GetVisualDescendants())
                {
                    if (visual is Button button && NameOf(button) == name && TryClick(button))
                    {
                        return true;
                    }
                }

                return false;
            },
            $"The button '{name}' can receive input.");

    /// <summary>Waits until a control can receive input, then clicks it.</summary>
    /// <param name="control">Control to click.</param>
    /// <returns>Completion of the click.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task ClickWhenReadyAsync(Control control) =>
        UntilAsync(() =>
        {
            Draw();
            return TryClick(control);
        });

    /// <summary>Returns the name that a screen reader announces for a button.</summary>
    /// <param name="button">Button.</param>
    /// <returns>The name.</returns>
    internal static string? NameOf(Button button) => Avalonia.Automation.AutomationProperties.GetName(button) ?? button.Content as string;

    /// <summary>Returns the control that has the keyboard.</summary>
    /// <param name="view">Control in the window.</param>
    /// <returns>The control, or null.</returns>
    internal static Control? Focused(Visual view) => TopLevel.GetTopLevel(view)!.FocusManager!.GetFocusedElement() as Control;

    /// <summary>Takes the keyboard away from every control, as after a click beside them.</summary>
    /// <param name="view">Control in the window.</param>
    internal static void ClearFocus(Visual view)
    {
        _ = TopLevel.GetTopLevel(view)!.FocusManager!.Focus(null);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Changes the size of the window that contains a control.</summary>
    /// <param name="view">Control in the window.</param>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    internal static void Resize(Visual view, double width, double height)
    {
        var window = (Window)TopLevel.GetTopLevel(view)!;
        (window.Width, window.Height) = (width, height);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Sends pointer input after the control has been laid out.</summary>
    /// <param name="control">Control to click.</param>
    /// <param name="button">Mouse button.</param>
    /// <param name="count">Number of clicks.</param>
    private static void ClickAtCenter(Control control, MouseButton button, int count)
    {
        var window = TopLevel.GetTopLevel(control)!;
        var point = control.TranslatePoint(new Rect(control.Bounds.Size).Center, window)!.Value;
        for (var click = 0; click < count; click++)
        {
            window.MouseDown(point, button);
            window.MouseUp(point, button);
        }

        // The tooltip of the control would cover it, because popups are drawn inside the window here.
        window.MouseMove(default);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Checks visibility, input state and layout before clicking.</summary>
    /// <param name="control">Control to check.</param>
    /// <returns>Whether the control can receive input.</returns>
    private static bool IsReady(Control control) =>
        control.IsEffectivelyVisible && control.IsEffectivelyEnabled && control.IsArrangeValid
        && control.Bounds.Width > 0 && control.Bounds.Height > 0 && TopLevel.GetTopLevel(control) is not null;

    /// <summary>Clicks a control that can receive input.</summary>
    /// <param name="control">Control to click, if present.</param>
    /// <returns>Whether a click was sent.</returns>
    private static bool TryClick(Control? control)
    {
        if (control is null || !IsReady(control))
        {
            return false;
        }

        ClickAtCenter(control, MouseButton.Left, 1);
        return true;
    }

    /// <summary>Reads the dialog that is open, or the whole window.</summary>
    /// <param name="view">Application view.</param>
    /// <returns>Its visible texts.</returns>
    private static string Texts(MainView view)
    {
        Visual root = view.Shell.Dialogs.IsOpen ? view.Shell.Dialogs : view;
        var texts = new List<string>();
        foreach (var visual in root.GetVisualDescendants())
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Text: { Length: > 0 } text })
            {
                texts.Add(text);
            }
        }

        return string.Join(" | ", texts);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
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
    private static readonly TimeSpan Limit = TestHangGuard.Duration;

    /// <summary>Longest check. One that waits for a dialog which nobody answers would never end.</summary>
    private static readonly TimeSpan CheckLimit = TestHangGuard.Duration;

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

    /// <summary>Moves the keyboard to a control.</summary>
    /// <param name="control">Control, which has to accept the keyboard at once.</param>
    /// <exception cref="InvalidOperationException">The keyboard is somewhere else.</exception>
    internal static void Focus(Control control)
    {
        _ = control.Focus();
        if (!control.IsKeyboardFocusWithin)
        {
            throw new InvalidOperationException($"{Describe(control)} did not take the keyboard. {Describe(Focused(control))} has it.");
        }
    }

    /// <summary>Replaces the text of a field with keys.</summary>
    /// <param name="box">Field.</param>
    /// <param name="text">New text.</param>
    /// <exception cref="InvalidOperationException">The field did not receive the text.</exception>
    internal static void Enter(TextBox box, string text)
    {
        Focus(box);
        Press(box, PhysicalKey.A, RawInputModifiers.Control);
        if (text.Length == 0)
        {
            Press(box, PhysicalKey.Delete);
        }

        Type(box, text);
        if ((box.Text ?? string.Empty) != text)
        {
            throw new InvalidOperationException($"{Describe(box)} did not receive '{text}'. It shows '{box.Text}', and {Describe(Focused(box))} has the keyboard.");
        }
    }

    /// <summary>Applies the topmost dialog with the Enter key or with a button, and waits until it has disappeared.</summary>
    /// <param name="dialogs">Dialogs of the window.</param>
    /// <param name="button">Text of the button, or null for the Enter key.</param>
    /// <returns>Completion when the dialog has disappeared. What it has started can still run.</returns>
    /// <exception cref="InvalidOperationException">No dialog is open, or it stays open without doing anything.</exception>
    internal static async Task SubmitAsync(DialogHost dialogs, string? button = null)
    {
        var layer = Open(dialogs) ?? throw new InvalidOperationException("No dialog is open that could be applied.");
        if (button is null)
        {
            Press(dialogs, PhysicalKey.Enter);
        }
        else
        {
            Click(layer, button);
        }

        await DisappearsAsync(dialogs, layer, button ?? "the Enter key");
    }

    /// <summary>Applies the topmost dialog with the Enter key or with a button, and waits for the work that has asked.</summary>
    /// <param name="dialogs">Dialogs of the window.</param>
    /// <param name="work">Work that waits for the answer.</param>
    /// <param name="button">Text of the button, or null for the Enter key.</param>
    /// <returns>Completion of the work.</returns>
    /// <exception cref="InvalidOperationException">No dialog is open, or it stays open without doing anything.</exception>
    internal static async Task SubmitAsync(DialogHost dialogs, Task work, string? button = null)
    {
        await SubmitAsync(dialogs, button);
        await work;
    }

    /// <summary>Waits until every dialog is closed, after the topmost one was answered.</summary>
    /// <param name="dialogs">Dialogs of the window.</param>
    /// <returns>Completion when no dialog is open.</returns>
    /// <exception cref="InvalidOperationException">The topmost dialog stays open without doing anything.</exception>
    internal static async Task ClosedAsync(DialogHost dialogs)
    {
        Dispatcher.UIThread.RunJobs();
        if (Open(dialogs) is { } layer)
        {
            await DisappearsAsync(dialogs, layer, "the answer");
        }

        await UntilAsync(() => !dialogs.IsOpen);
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

    /// <summary>Sends pointer input after the control has been laid out.</summary>
    /// <param name="control">Control to click.</param>
    /// <param name="button">Mouse button.</param>
    /// <param name="count">Number of clicks.</param>
    /// <param name="measured">Runs between the measurement and the first press, or null.</param>
    internal static void ClickAtCenter(Control control, MouseButton button, int count, Action? measured = null)
    {
        var window = TopLevel.GetTopLevel(control)!;
        var point = Center()!.Value;
        measured?.Invoke();
        var isReached = false;
        EventHandler<PointerPressedEventArgs> pressed = (_, _) => isReached = true;
        control.AddHandler(InputElement.PointerPressedEvent, pressed, RoutingStrategies.Tunnel, true);
        Press();

        // Every press first runs waiting work. A list that arrived in the meantime can have moved the control away from the measured place.
        while (!isReached && Center() is { } center && center != point)
        {
            point = center;
            Press();
        }

        for (var click = 1; click < count; click++)
        {
            Press();
        }

        control.RemoveHandler(InputElement.PointerPressedEvent, pressed);

        // The tooltip of the control would cover it, because popups are drawn inside the window here.
        window.MouseMove(default);
        Dispatcher.UIThread.RunJobs();

        Point? Center() => control.TranslatePoint(new Rect(control.Bounds.Size).Center, window);

        void Press()
        {
            window.MouseDown(point, button);
            window.MouseUp(point, button);
        }
    }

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

    /// <summary>Finds the topmost dialog that waits for an answer or runs its action.</summary>
    /// <param name="dialogs">Dialogs of the window.</param>
    /// <returns>The dialog, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DialogLayer? Open(DialogHost dialogs) => Array.FindLast([.. dialogs.Children], static child => child is DialogLayer { Closed.IsCompleted: false }) as DialogLayer;

    /// <summary>Waits until an answered dialog has disappeared. One that is open without a running action has refused its answer, and would wait for the next one forever.</summary>
    /// <param name="dialogs">Dialogs of the window.</param>
    /// <param name="layer">Dialog.</param>
    /// <param name="answer">Name of the answer for a failure.</param>
    /// <returns>Completion when the dialog has disappeared.</returns>
    /// <exception cref="InvalidOperationException">The dialog did not accept the answer.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task DisappearsAsync(DialogHost dialogs, DialogLayer layer, string answer) => UntilAsync(() => layer is { Closed.IsCompleted: false, Running: null }
        ? throw new InvalidOperationException($"The dialog did not accept {answer}, and {Describe(Focused(dialogs))} has the keyboard. It shows: {Texts(layer)}")
        : !dialogs.Children.Contains(layer));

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

    /// <summary>Names a control for a failure.</summary>
    /// <param name="control">Control, or null.</param>
    /// <returns>Its type and its accessible name.</returns>
    private static string Describe(Control? control) =>
        control is null ? "No control" : $"The {control.GetType().Name} '{Avalonia.Automation.AutomationProperties.GetName(control) ?? (control as Button)?.Content as string}'";

    /// <summary>Reads the dialog that is open, or the whole window.</summary>
    /// <param name="view">Application view.</param>
    /// <returns>Its visible texts.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Texts(MainView view) => Texts(view.Shell.Dialogs.IsOpen ? view.Shell.Dialogs : (Visual)view);

    /// <summary>Reads the visible texts of a control.</summary>
    /// <param name="root">Control.</param>
    /// <returns>The texts in the order of the visual tree.</returns>
    private static string Texts(Visual root)
    {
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

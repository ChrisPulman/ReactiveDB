// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Tests.Views.Charts;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that the buttons of the status bar do what they showed when the user aimed at them, although operations start and end meanwhile.</summary>
public sealed class StatusBarButtonTests
{
    /// <summary>Button that explains a failure.</summary>
    private const string Details = "Details";

    /// <summary>Operation that starts first.</summary>
    private const string Older = "Backing up";

    /// <summary>Operation between the others.</summary>
    private const string Middle = "Exporting";

    /// <summary>Operation that starts last.</summary>
    private const string Newer = "Counting rows";

    /// <summary>Message of a failure.</summary>
    private const string Failure = "The disk is full.";

    /// <summary>Message of a successful action.</summary>
    private const string Notice = "Copied 3 values";

    /// <summary>Text of the button that lists two operations.</summary>
    private const string Both = "2 running";

    /// <summary>Time that no check needs.</summary>
    private static readonly TimeSpan LongTime = TimeSpan.FromHours(1);

    /// <summary>Cancel stops the operation that it showed when the mouse button was pressed, although another one ends or starts before the release.</summary>
    /// <param name="ends">Whether the shown operation ends, instead of another one that starts.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldCancelStopsTheShownWork(bool ends) => Interface.RunAsync(async view =>
    {
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        bar.ReactionTime = TimeSpan.Zero;
        var gates = new Dictionary<string, TaskCompletionSource>();
        var running = new List<Task> { Start(work, gates, Older) };
        if (ends)
        {
            running.Add(Start(work, gates, Newer));
        }

        var shown = ends ? Newer : Older;
        await Interface.UntilAsync(() => Has(bar, shown));
        var older = work.Items.Value[0];
        var mouse = HeldMouse.Press(CancelOf(bar, shown));
        if (ends)
        {
            gates[Newer].SetResult();
        }
        else
        {
            running.Add(Start(work, gates, Newer));
        }

        await Interface.UntilAsync(() => work.Items.Value.Count == (ends ? 1 : 1 + 1));
        await Task.Yield();
        mouse.Release();
        await Assert.That(older.IsCanceling).IsEqualTo(!ends);
        await Assert.That(work.Items.Value[^1].IsCanceling).IsFalse();
        await EndAsync(gates, running);
    });

    /// <summary>The key that comes right after the end of the shown operation does not cancel the one that takes its place, and a later one does.</summary>
    /// <param name="key">Key that presses a button.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(PhysicalKey.Enter)]
    [Arguments(PhysicalKey.Space)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlyKeyStopsNothingElse(PhysicalKey key) => Interface.RunAsync(async view =>
    {
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        bar.ReactionTime = LongTime;
        var gates = new Dictionary<string, TaskCompletionSource>();
        List<Task> running = [Start(work, gates, Older), Start(work, gates, Newer)];
        await Interface.UntilAsync(() => Has(bar, Newer));
        var older = work.Items.Value[0];
        Interface.Focus(CancelOf(bar, Newer));
        gates[Newer].SetResult();
        await Interface.UntilAsync(() => Has(bar, Older));
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(CancelOf(bar, Older));
        Interface.Press(view, key);
        await Assert.That(older.IsCanceling).IsFalse();
        bar.ReactionTime = TimeSpan.Zero;
        Interface.Press(view, key);
        await Assert.That(older.IsCanceling).IsTrue();
        await EndAsync(gates, running);
    });

    /// <summary>A click that was meant for the message does not stop the operation whose button appears in its place, and a later one does.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlyClickStopsNothing() => Interface.RunAsync(static async view =>
    {
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        bar.ReactionTime = LongTime;
        work.Report(Notice);
        var gates = new Dictionary<string, TaskCompletionSource>();
        List<Task> running = [Start(work, gates, Older)];
        await Interface.UntilAsync(() => Has(bar, Older));
        var older = work.Items.Value[0];
        Interface.Click(CancelOf(bar, Older));
        await Assert.That(older.IsCanceling).IsFalse();
        bar.ReactionTime = TimeSpan.Zero;
        Interface.Click(CancelOf(bar, Older));
        await Assert.That(older.IsCanceling).IsTrue();
        await EndAsync(gates, running);
    });

    /// <summary>The operation whose Cancel button the user has reached stays when another one starts, so that the next click or key stops it.</summary>
    /// <param name="byMouse">Whether the mouse is used.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReachedCancelStaysWithItsWork(bool byMouse) => Interface.RunAsync(async view =>
    {
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        bar.ReactionTime = TimeSpan.Zero;
        var gates = new Dictionary<string, TaskCompletionSource>();
        List<Task> running = [Start(work, gates, Older)];
        await Interface.UntilAsync(() => Has(bar, Older));
        var button = CancelOf(bar, Older);
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, view)!.Value;
        var window = TopLevel.GetTopLevel(view)!;
        if (byMouse)
        {
            window.MouseMove(point);
            await Assert.That(button.IsPointerOver).IsTrue();
        }
        else
        {
            await Assert.That(button.Focus()).IsTrue();
        }

        running.Add(Start(work, gates, Newer));
        await Interface.UntilAsync(() => Interface.Find<Button>(bar, static button => button.Content is Both).IsEffectivelyVisible);
        await Assert.That(Has(bar, Older)).IsTrue();
        var (older, newer) = (work.Items.Value[0], work.Items.Value[1]);
        if (byMouse)
        {
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
        }
        else
        {
            Interface.Press(view, PhysicalKey.Enter);
        }

        await Assert.That(older.IsCanceling).IsTrue();
        await Assert.That(newer.IsCanceling).IsFalse();
        await EndAsync(gates, running);
    });

    /// <summary>A click that was meant for a row of the open list does not stop the operation that has just come to its place.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NewRowTakesNoClick() => Interface.RunAsync(static async view =>
    {
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        bar.ReactionTime = TimeSpan.Zero;
        var gates = new Dictionary<string, TaskCompletionSource>();
        List<Task> running = [Start(work, gates, Older), Start(work, gates, Middle)];
        await Interface.UntilAsync(() => Has(bar, Middle));
        Interface.Click(Interface.Find<Button>(bar, static button => button.Content is Both));
        var list = Interface.Find<FlyoutPresenter>(TopLevel.GetTopLevel(view)!);
        bar.ReactionTime = LongTime;
        running.Add(Start(work, gates, Newer));
        await Interface.UntilAsync(() => Has(list, Newer));
        var newer = work.Items.Value[^1];
        Interface.Click(CancelOf(list, Newer));
        await Assert.That(newer.IsCanceling).IsFalse();
        await EndAsync(gates, running);
    });

    /// <summary>Each operation keeps its row in the open list, for a held mouse button and for the keyboard, when another one ends.</summary>
    /// <param name="byMouse">Whether the mouse is used.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ListKeepsTheRowOfEachOperation(bool byMouse) => Interface.RunAsync(async view =>
    {
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        bar.ReactionTime = TimeSpan.Zero;
        var gates = new Dictionary<string, TaskCompletionSource>();
        List<Task> running = [Start(work, gates, Older), Start(work, gates, Middle), Start(work, gates, Newer)];
        await Interface.UntilAsync(() => Has(bar, Newer));
        var (older, middle) = (work.Items.Value[0], work.Items.Value[1]);
        Interface.Click(Interface.Find<Button>(bar, static button => button.Content is "3 running"));
        var list = Interface.Find<FlyoutPresenter>(TopLevel.GetTopLevel(view)!);
        var button = CancelOf(list, byMouse ? Middle : Older);
        var mouse = byMouse ? HeldMouse.Press(button) : null;
        _ = byMouse || button.Focus();
        gates[Newer].SetResult();
        await Interface.UntilAsync(() => work.Items.Value.Count == 1 + 1);
        await Task.Yield();
        mouse?.Release();
        if (!byMouse)
        {
            await Assert.That(Interface.Focused(view)).IsSameReferenceAs(button);
            Interface.Press(view, PhysicalKey.Space);
        }

        await Assert.That(older.IsCanceling).IsEqualTo(!byMouse);
        await Assert.That(middle.IsCanceling).IsEqualTo(byMouse);
        await EndAsync(gates, running);
    });

    /// <summary>When the row with the keyboard disappears, the next row receives it, and a key meant for the earlier one cancels nothing. At the end, the page has the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EndedRowPassesTheKeyboardOn() => Interface.RunAsync(static async view =>
    {
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        bar.ReactionTime = TimeSpan.Zero;
        var page = view.Shell.Pages.Open("page", static () => new FakePage("page"));
        var gates = new Dictionary<string, TaskCompletionSource>();
        List<Task> running = [Start(work, gates, Older), Start(work, gates, Newer)];
        await Interface.UntilAsync(() => Has(bar, Newer));
        var older = work.Items.Value[0];
        Interface.Click(Interface.Find<Button>(bar, static button => button.Content is Both));
        var list = Interface.Find<FlyoutPresenter>(TopLevel.GetTopLevel(view)!);
        Interface.Focus(CancelOf(list, Newer));
        bar.ReactionTime = LongTime;
        gates[Newer].SetResult();
        await Interface.UntilAsync(() => ReferenceEquals(Interface.Focused(view), CancelOf(list, Older)));
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(older.IsCanceling).IsFalse();
        gates[Older].SetResult();
        await Interface.UntilAsync(() => FocusFinder.IsWithin(page.View));
        await Assert.That(TopLevel.GetTopLevel(list)).IsNull();
        await EndAsync(gates, running);
    });

    /// <summary>A held button of a message shows the message that the user has read, although it was removed or replaced meanwhile.</summary>
    /// <param name="next">Next message, or an empty text when an operation removes the first one.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("Exported to rows.csv")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldButtonKeepsItsMessage(string next) => Interface.RunAsync(async view =>
    {
        var (bar, shell) = (Interface.Find<StatusBar>(view), view.Shell);
        bar.ReactionTime = TimeSpan.Zero;
        shell.Work.Report(new IOException(Failure));
        var mouse = HeldMouse.Press(Interface.Find<Button>(bar, static button => button.Content is Details));
        shell.Work.Report(next);
        mouse.Release();
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
        await Assert.That(Interface.Find<TextBlock>(shell.Dialogs, static block => block.Text?.Contains(Failure, StringComparison.Ordinal) is true).IsEffectivelyVisible).IsTrue();
        await Interface.UntilAsync(() => !Interface.Find<Button>(bar, static button => button.Content is Details).IsEffectivelyVisible);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo(next);
    });

    /// <summary>A message that arrives while the button that dismisses the earlier one is held is not removed with it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LaterMessageIsNotDismissed() => Interface.RunAsync(static async view =>
    {
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        bar.ReactionTime = TimeSpan.Zero;
        work.Report(Notice);
        var mouse = HeldMouse.Press(Interface.Find<Button>(bar, static button => Interface.NameOf(button) == "Dismiss message"));
        work.Report(new IOException(Failure));
        mouse.Release();
        await Interface.UntilAsync(() => Interface.Find<Button>(bar, static button => button.Content is Details).IsEffectivelyVisible);
        await Assert.That(work.Latest.Value.Text).Contains(Failure);
    });

    /// <summary>Whoever dismisses a message in the moment in which the next one takes its place does not lose the next one.</summary>
    /// <param name="byMouse">Whether the mouse is used.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UnseenMessageIsNotDismissed(bool byMouse) => Interface.RunAsync(async view =>
    {
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        bar.ReactionTime = LongTime;
        work.Report(Notice);
        var button = Interface.Find<Button>(bar, static button => Interface.NameOf(button) == "Dismiss message");
        await Assert.That(button.Focus()).IsTrue();
        work.Report(new IOException(Failure));
        Dismiss();
        await Assert.That(work.Latest.Value.Text).Contains(Failure);
        bar.ReactionTime = TimeSpan.Zero;
        Dismiss();
        await Assert.That(work.Latest.Value.Text).IsEmpty();

        void Dismiss()
        {
            if (byMouse)
            {
                Interface.Click(button);
            }
            else
            {
                Interface.Press(view, PhysicalKey.Enter);
            }
        }
    });

    /// <summary>A key that comes too late for a button of the bar does not replace the selected text of the editor, which has the keyboard then.</summary>
    /// <param name="name">Button.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Dismiss message")]
    [Arguments($"Cancel: {Older}")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateKeyReplacesNoText(string name) => Interface.RunAsync(async view =>
    {
        const string sql = "SELECT 1";
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        bar.ReactionTime = LongTime;
        view.Shell.OpenEditor!(await ChartWindow.OpenAsync(view), sql, null);
        var editor = Interface.Find<QueryView>(view);
        editor.FocusEditor();
        Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
        await Assert.That(editor.Editor.Buffer.Selected).IsEqualTo(sql);
        work.Report(new IOException(Failure));
        var gates = new Dictionary<string, TaskCompletionSource>();
        List<Task> running = [Start(work, gates, Older)];
        await Interface.UntilAsync(() => Has(bar, Older));
        await Assert.That(Interface.Find<Button>(bar, button => Interface.NameOf(button) == name && button.IsEffectivelyVisible).Focus()).IsTrue();
        gates[Older].SetResult();
        await Interface.UntilAsync(() => editor.Editor.IsFocused);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(editor.Sql).IsEqualTo(sql);

        // The next one is meant for the editor.
        bar.ReactionTime = TimeSpan.Zero;
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(editor.Sql).IsNotEqualTo(sql);
        await EndAsync(gates, running);
    });

    /// <summary>When the button with the keyboard disappears together with its message or operation, the page receives the keyboard.</summary>
    /// <param name="name">Button.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Dismiss message")]
    [Arguments($"Cancel: {Older}")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HiddenButtonPassesTheKeyboardOn(string name) => Interface.RunAsync(async view =>
    {
        var (bar, work) = (Interface.Find<StatusBar>(view), view.Shell.Work);
        var page = view.Shell.Pages.Open("page", static () => new FakePage("page"));
        work.Report(new IOException(Failure));
        var gates = new Dictionary<string, TaskCompletionSource>();
        List<Task> running = [Start(work, gates, Older)];
        await Interface.UntilAsync(() => Has(bar, Older));
        Interface.Focus(Interface.Find<Button>(bar, button => Interface.NameOf(button) == name && button.IsEffectivelyVisible));
        await Assert.That(FocusFinder.IsWithin(bar)).IsTrue();

        // An operation that succeeds removes the message of an earlier failure.
        gates[Older].SetResult();
        await Interface.UntilAsync(() => FocusFinder.IsWithin(page.View));
        await Assert.That(work.Latest.Value.Text).IsEmpty();
        await EndAsync(gates, running);
    });

    /// <summary>Starts an operation that waits for its gate.</summary>
    /// <param name="work">Operations.</param>
    /// <param name="gates">Receives the gate.</param>
    /// <param name="name">Name.</param>
    /// <returns>Completion of the operation.</returns>
    private static Task<(bool Succeeded, bool Result)> Start(WorkTracker work, Dictionary<string, TaskCompletionSource> gates, string name)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        gates.Add(name, gate);
        return work.RunAsync(name, async token =>
        {
            await gate.Task.WaitAsync(token);
            return true;
        });
    }

    /// <summary>Ends every operation.</summary>
    /// <param name="gates">Gates.</param>
    /// <param name="running">Operations.</param>
    /// <returns>Completion of all.</returns>
    private static async Task EndAsync(Dictionary<string, TaskCompletionSource> gates, List<Task> running)
    {
        foreach (var gate in gates.Values)
        {
            _ = gate.TrySetResult();
        }

        await Task.WhenAll(running);
    }

    /// <summary>Finds the button that cancels an operation.</summary>
    /// <param name="root">Bar or list.</param>
    /// <param name="name">Operation.</param>
    /// <returns>The button.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Button CancelOf(Control root, string name) => Interface.Find<Button>(root, button => Interface.NameOf(button) == $"Cancel: {name}" && button.IsEffectivelyVisible);

    /// <summary>Reports whether an operation is shown.</summary>
    /// <param name="root">Bar or list.</param>
    /// <param name="name">Operation.</param>
    /// <returns>Whether its button is visible.</returns>
    private static bool Has(Control root, string name)
    {
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root))
        {
            if (visual is Button { IsEffectivelyVisible: true } button && Interface.NameOf(button) == $"Cancel: {name}")
            {
                return true;
            }
        }

        return false;
    }
}

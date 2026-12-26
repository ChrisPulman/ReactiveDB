// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Features.Design;
using ReactiveDB.UI.Tests.Features.Guides;
using ReactiveDB.UI.Tests.Features.Tables;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Guides;

namespace ReactiveDB.UI.Tests.Views.Guides;

/// <summary>Checks answers when something goes wrong.</summary>
public sealed class AnswerViewTests
{
    /// <summary>Largest number of rows.</summary>
    private const int Limit = 10;

    /// <summary>Creates a table.</summary>
    private const string Goods = "CREATE TABLE goods (id INTEGER); INSERT INTO goods VALUES (1)";

    /// <summary>Reads the table.</summary>
    private const string Read = "SELECT id FROM goods";

    /// <summary>Error that nobody expects.</summary>
    private const string Broken = "The wheel is stuck.";

    /// <summary>An unexpected error is shown in place of the answer, and the next question is answered.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ErrorsLeaveTheViewUsable() => Interface.RunAsync(static async view =>
    {
        var fails = true;
        var session = await TablePage.CreateAsync("CREATE TABLE goods (id INTEGER)");
        await view.Shell.Sources.AddAsync(session, null);
        ResultPane pane = new("Broken", _ => fails ? throw new InvalidOperationException(Broken) : false, static _ => throw new InvalidOperationException(Broken));
        await using var answer = AnswerView.Create(session, [pane], view.Shell.Work, Limit);
        var window = new Window { Content = answer };
        window.Show();
        answer.Ask("One", "SELECT 1 AS n");
        await Interface.UntilAsync(() => GuidePages.Texts(answer).Contains(Broken, StringComparison.Ordinal));
        await Assert.That(Cancel(answer).IsVisible).IsFalse();
        fails = false;
        answer.Ask("Two", "SELECT 2 AS n");
        await Assert.That(await GuidePages.ReadAsync(answer)).IsEqualTo("2");
        window.Close();
    });

    /// <summary>A pressed action keeps its click when the query ends, and the rows keep their place.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ActionsKeepTheirPlace() => Interface.RunAsync(static async view =>
    {
        var clicks = 0;
        var session = await DesignWindow.OpenHeldAsync(view, Goods);
        await using var answer = AnswerView.Create(session, [], view.Shell.Work, Limit);
        var action = Build.Action("Open in editor", "Continue with the SQL in an editor", () => clicks++);
        answer.Actions.Children.Add(action);
        var window = new Window { Content = answer };
        window.Show();
        var gate = session.Hold(Read);
        answer.Ask("One", Read);
        await Interface.UntilAsync(() => gate.IsReached);
        await Assert.That(Cancel(answer).IsVisible).IsTrue();
        window.UpdateLayout();
        var place = answer.Results.Bounds;
        var status = ((DockPanel)Cancel(answer).Parent!).Children[^1];
        var start = status.Bounds.X;
        var mouse = HeldMouse.Press(action);
        gate.Open();
        await Interface.UntilAsync(() => answer.IsAnswered && !Cancel(answer).IsVisible);
        window.UpdateLayout();
        mouse.Release();
        await Assert.That(clicks).IsEqualTo(1);
        await Assert.That(answer.Results.Bounds).IsEqualTo(place);
        await Assert.That(status.Bounds.X).IsEqualTo(start);
        window.Close();
    });

    /// <summary>The keyboard stays in the answer when the button to cancel or the rows disappear below it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeyboardStaysAfterTheQuery() => Interface.RunAsync(static async view =>
    {
        var left = 0;
        var session = await DesignWindow.OpenHeldAsync(view, Goods);
        await using var answer = AnswerView.Create(session, [], view.Shell.Work, Limit);
        answer.Leave = () => left++;
        var window = new Window { Content = answer };
        window.Show();
        var gate = session.Hold(Read);
        answer.Ask("One", Read);
        await Interface.UntilAsync(() => gate.IsReached);
        window.UpdateLayout();
        await Assert.That(Cancel(answer).Focus()).IsTrue();
        gate.Open();
        await Interface.UntilAsync(() => answer.IsAnswered && !Cancel(answer).IsVisible);
        await Assert.That(answer.Results.Grid.IsFocused).IsTrue();

        answer.Ask("Two", $"{Read} WHERE missing = 1");
        await GuidePages.AnsweredAsync(answer);
        await Interface.UntilAsync(() => !Cancel(answer).IsVisible);
        await Assert.That(answer.Results.Grid.IsEffectivelyVisible).IsFalse();
        await Assert.That(FocusFinder.IsWithin(answer)).IsTrue();
        await Assert.That(left).IsEqualTo(0);

        answer.Wait("Three", "Choose a table.");
        await Assert.That(FocusFinder.IsWithin(answer) || left == 1).IsTrue();
        window.Close();
    });

    /// <summary>The error of work that a control does not wait for reaches the interface thread, where the application shows it. Stopped work is no error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ErrorsOfIgnoredWorkAreShown() => Interface.RunAsync(static async _ =>
    {
        using var work = new WorkTracker();
        var faults = new Faults(work, TimeProvider.System);
        DispatcherUnhandledExceptionEventHandler handler = (_, e) => e.Handled = faults.Report(e.Exception);
        Dispatcher.UIThread.UnhandledException += handler;
        try
        {
            Task.FromCanceled(new(true)).Watch();
            Task.CompletedTask.Watch();
            Dispatcher.UIThread.RunJobs();
            await Assert.That(work.Latest.Value.Text).IsEmpty();
            Task.FromException(new InvalidOperationException(Broken)).Watch();
            await Interface.UntilAsync(() => work.Latest.Value.Text.Contains(Broken, StringComparison.Ordinal));
        }
        finally
        {
            Dispatcher.UIThread.UnhandledException -= handler;
        }
    });

    /// <summary>Finds the button that stops a query.</summary>
    /// <param name="answer">Answer.</param>
    /// <returns>The button, which can be hidden.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Button Cancel(AnswerView answer) => Interface.Find<Button>(answer, static button => button.Content is "Cancel");
}

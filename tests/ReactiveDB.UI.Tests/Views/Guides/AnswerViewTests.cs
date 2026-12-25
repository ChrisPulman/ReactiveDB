// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Threading;
using ReactiveDB.UI.State;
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
        var window = new Avalonia.Controls.Window { Content = answer };
        window.Show();
        answer.Ask("One", "SELECT 1 AS n");
        await Interface.UntilAsync(() => GuidePages.Texts(answer).Contains(Broken, StringComparison.Ordinal));
        await Assert.That(Interface.Find<Avalonia.Controls.Button>(answer, static button => button.Content is "Cancel").IsVisible).IsFalse();
        fails = false;
        answer.Ask("Two", "SELECT 2 AS n");
        await Assert.That(await GuidePages.ReadAsync(answer)).IsEqualTo("2");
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
}

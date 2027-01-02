// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the bar that shows running operations and messages.</summary>
public sealed class StatusBarTests
{
    /// <summary>Operation that starts first.</summary>
    private const string OlderWork = "Backing up";

    /// <summary>Message of an error.</summary>
    private const string Failure = "The disk is full.";

    /// <summary>Time a message stays in the checks.</summary>
    private static readonly TimeSpan ShortTime = TimeSpan.FromMilliseconds(60);

    /// <summary>The bar keeps its height, so that the rows above it stay in their place, and messages of successful actions disappear.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MessagesDisappear() => Interface.RunAsync(static async view =>
    {
        var (bar, work) = (Bar(view), view.Shell.Work);
        var height = bar.Bounds.Height;

        // A slow computer can need longer than the short time to display the message, so it starts to pass only after it was seen.
        bar.NoticeTime = TimeSpan.MaxValue;
        work.Report("Exported to /tmp/rows.csv");
        await Interface.UntilAsync(() => HasText(bar, "Exported"));
        await Assert.That(bar.Bounds.Height).IsEqualTo(height);
        bar.NoticeTime = ShortTime;
        await Interface.UntilAsync(() => work.Latest.Value.Text.Length == 0);
        await Interface.UntilAsync(() => !HasText(bar, "Exported"));
        await Assert.That(bar.Bounds.Height).IsEqualTo(height);
    });

    /// <summary>A small window gives the place of the empty bar to its page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SmallWindowsHaveNoEmptyBar() => Interface.RunAsync(static async view =>
    {
        const double width = 900;
        const double small = 420;
        const double tall = 700;
        var bar = Bar(view);
        Interface.Resize(view, width, small);
        await Assert.That(bar.IsVisible).IsFalse();
        view.Shell.Work.Report(OlderWork);
        await Assert.That(bar.IsVisible).IsTrue();
        view.Shell.Work.Report(string.Empty);
        await Assert.That(bar.IsVisible).IsFalse();
        Interface.Resize(view, width, tall);
        await Assert.That(bar.IsVisible).IsTrue();
    });

    /// <summary>An error stays until it is dismissed and can be copied.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ErrorsStayAndCanBeCopied() => Interface.RunAsync(static async view =>
    {
        var (bar, work) = (Bar(view), view.Shell.Work);
        bar.NoticeTime = ShortTime;
        work.Report(new InvalidOperationException(Failure));
        await Task.Delay(ShortTime + ShortTime);
        await Assert.That(HasText(bar, Failure)).IsTrue();
        Interface.Click(bar, "Copy");
        var clipboard = TopLevel.GetTopLevel(view)!.Clipboard!;
        await Interface.UntilAsync(() => clipboard.TryGetTextAsync().IsCompleted);
        await Assert.That(await clipboard.TryGetTextAsync()).Contains(Failure);
        Interface.Click(bar, "Dismiss message");
        await Interface.UntilAsync(() => work.Latest.Value.Text.Length == 0);
    });

    /// <summary>The newest operation is shown with its progress, a button lists the others, and each can be canceled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RunningWorkIsShown() => Interface.RunAsync(static async view =>
    {
        var (bar, work) = (Bar(view), view.Shell.Work);
        var first = work.RunAsync(OlderWork, WaitAsync);
        var second = work.RunAsync("Exporting", WaitAsync);
        await Interface.UntilAsync(() => HasText(bar, "Exporting"));
        await Assert.That(Interface.Find<ProgressBar>(bar).IsEffectivelyVisible).IsTrue();
        await Assert.That(HasText(bar, OlderWork)).IsFalse();
        Interface.Click(bar, "Cancel: Exporting");
        await Assert.That((await second).Succeeded).IsFalse();
        await Interface.UntilAsync(() => HasText(bar, OlderWork));
        Interface.Click(bar, $"Cancel: {OlderWork}");
        await Assert.That((await first).Succeeded).IsFalse();
        await Interface.UntilAsync(() => work.Items.Value.Count == 0);
    });

    /// <summary>A long name gives way to the progress, which is never cut.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ProgressIsNeverCut() => Interface.RunAsync(static async view =>
    {
        const string progress = "1,234,567 rows of measurements_of_every_station";
        const double smallest = 640;
        var (bar, work) = (Bar(view), view.Shell.Work);
        Interface.Resize(view, smallest, smallest);
        using var stop = new CancellationTokenSource();
        var running = work.RunAsync(new("Copying measurements_of_every_station from the server of the head office to archive", null), async (reports, token) =>
        {
            reports.Report(new(progress));
            await Task.Delay(Timeout.Infinite, stop.Token);
            return true;
        });
        await Interface.UntilAsync(() => HasText(bar, progress));
        var text = Interface.Find<TextBlock>(bar, static block => block.Text?.StartsWith(progress, StringComparison.Ordinal) is true);
        await Assert.That(text.TextLayout.TextLines[0].HasCollapsed).IsFalse();
        await Assert.That(text.TranslatePoint(new(text.Bounds.Width, 0), view)!.Value.X).IsLessThanOrEqualTo(smallest);
        await stop.CancelAsync();
        _ = await running;
    });

    /// <summary>The list of the running operations opens more than once, and every button in it is complete.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RunningWorkIsListed() => Interface.RunAsync(static async view =>
    {
        const int times = 2;
        const string name = "Downloading sales-of-the-whole-year-2026.csv, 7 MiB of 91.6 MiB";
        var (bar, work, window) = (Bar(view), view.Shell.Work, TopLevel.GetTopLevel(view)!);
        var first = work.RunAsync(OlderWork, WaitAsync);
        var second = work.RunAsync(name, WaitAsync);
        await Interface.UntilAsync(() => HasText(bar, "Downloading"));
        for (var time = 0; time < times; time++)
        {
            Interface.Click(Interface.Find<Button>(bar, static button => button.Content is "2 running"));
            var list = Interface.Find<FlyoutPresenter>(window);
            window.UpdateLayout();
            await Assert.That(string.Join('\n', LayoutCheck.Problems(list))).IsEmpty();
            var button = Interface.Find<Button>(list, static button => Interface.NameOf(button) == $"Cancel: {name}");
            var right = button.TranslatePoint(new(button.Bounds.Width, 0), list)!.Value.X;
            await Assert.That(right).IsLessThan(list.Bounds.Width - 1);
            await Assert.That(work.Latest.Value.Text).IsEmpty();
            Interface.Press(view, Avalonia.Input.PhysicalKey.Escape);
        }

        foreach (var item in work.Items.Value)
        {
            item.Cancel();
        }

        _ = await first;
        _ = await second;
    });

    /// <summary>A long progress takes the place of the name, and moves neither the indicator nor the button out of the list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LongProgressFitsIntoTheList() => Interface.RunAsync(static async view =>
    {
        const string name = "Importing the measurements of every station into the archive of the head office";
        const string progress = "1,234,567 rows of measurements";
        var (bar, work) = (Bar(view), view.Shell.Work);
        using var stop = new CancellationTokenSource();
        var first = work.RunAsync(OlderWork, WaitAsync);
        var second = work.RunAsync(new(name, null), async (reports, token) =>
        {
            reports.Report(new(progress));
            await Task.Delay(Timeout.Infinite, stop.Token);
            return true;
        });
        await Interface.UntilAsync(() => HasText(bar, progress));
        Interface.Click(Interface.Find<Button>(bar, static button => button.Content is "2 running"));
        var list = Interface.Find<FlyoutPresenter>(TopLevel.GetTopLevel(view)!);
        list.UpdateLayout();
        var indicator = Interface.Find<ProgressBar>(list);
        var button = Interface.Find<Button>(list, static button => Interface.NameOf(button) == $"Cancel: {name}");
        var text = Interface.Find<TextBlock>(list, static block => block.Text?.StartsWith(progress, StringComparison.Ordinal) is true);
        await Assert.That(indicator.TranslatePoint(default, list)!.Value.X).IsGreaterThanOrEqualTo(0);
        await Assert.That(button.TranslatePoint(new(button.Bounds.Width, 0), list)!.Value.X).IsLessThan(list.Bounds.Width);
        await Assert.That(text.TextLayout.TextLines[0].HasCollapsed).IsFalse();
        Interface.Press(view, Avalonia.Input.PhysicalKey.Escape);
        work.Items.Value[0].Cancel();
        await stop.CancelAsync();
        _ = await first;
        _ = await second;
    });

    /// <summary>A message stays readable beside a running operation, also in the smallest window.</summary>
    /// <param name="width">Width of the window.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640)]
    [Arguments(1024)]
    [Arguments(1920)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MessageFitsBesideRunningWork(int width) => Interface.RunAsync(async view =>
    {
        const string message = "The disk is full.";
        const double height = 420;
        Interface.Resize(view, width, height);
        var (bar, work) = (Bar(view), view.Shell.Work);
        var running = work.RunAsync(OlderWork, WaitAsync);
        var other = work.RunAsync("Downloading a file with a long name.csv, 4 MiB of 91 MiB", WaitAsync);
        work.Report(new InvalidOperationException(message));
        await Interface.UntilAsync(() => bar.IsVisible && work.Items.Value.Count > 1);
        await Interface.UntilAsync(() => HasText(bar, "Downloading"));
        view.UpdateLayout();
        var text = Interface.Find<TextBlock>(bar, static block => block.Text?.StartsWith(message, StringComparison.Ordinal) is true);
        await Assert.That(text.Bounds.Width).IsGreaterThan(text.TextLayout.Width - 1);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(bar))).IsEmpty();
        foreach (var item in work.Items.Value)
        {
            item.Cancel();
        }

        _ = await running;
        _ = await other;
    });

    /// <summary>Reports whether a visible text starts with some words.</summary>
    /// <param name="bar">Status bar.</param>
    /// <param name="text">Words.</param>
    /// <returns>Whether it is shown.</returns>
    private static bool HasText(StatusBar bar, string text)
    {
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(bar))
        {
            if (visual is TextBlock { IsEffectivelyVisible: true } block && block.Text?.StartsWith(text, StringComparison.Ordinal) is true)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Waits until it is canceled.</summary>
    /// <param name="token">Ends the wait.</param>
    /// <returns>Never a value.</returns>
    private static async Task<bool> WaitAsync(CancellationToken token)
    {
        await Task.Delay(Timeout.Infinite, token);
        return true;
    }

    /// <summary>Finds the bar.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The bar.</returns>
    /// <exception cref="InvalidOperationException">The view has no bar.</exception>
    private static StatusBar Bar(MainView view)
    {
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view))
        {
            if (visual is StatusBar bar)
            {
                return bar;
            }
        }

        throw new InvalidOperationException("The status bar is missing.");
    }
}

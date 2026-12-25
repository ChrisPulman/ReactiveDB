// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the bar that shows running operations and messages.</summary>
public sealed class StatusBarTests
{
    /// <summary>Operation that starts first.</summary>
    private const string OlderWork = "Backing up";

    /// <summary>Time a message stays in the checks.</summary>
    private static readonly TimeSpan ShortTime = TimeSpan.FromMilliseconds(60);

    /// <summary>The bar takes no space without content, and messages of successful actions disappear.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MessagesDisappear() => Interface.RunAsync(static async view =>
    {
        var (bar, work) = (Bar(view), view.Shell.Work);
        await Assert.That(bar.Bounds.Height).IsEqualTo(0);
        bar.NoticeTime = ShortTime;
        work.Report("Exported to /tmp/rows.csv");
        await Interface.UntilAsync(() => bar.IsVisible);
        await Interface.UntilAsync(() => !bar.IsVisible);
        await Assert.That(work.Latest.Value.Text).IsEmpty();
    });

    /// <summary>An error stays until it is dismissed and can be copied.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ErrorsStayAndCanBeCopied() => Interface.RunAsync(static async view =>
    {
        var (bar, work) = (Bar(view), view.Shell.Work);
        bar.NoticeTime = ShortTime;
        work.Report(new InvalidOperationException("The disk is full."));
        await Task.Delay(ShortTime + ShortTime);
        await Assert.That(bar.IsVisible).IsTrue();
        Interface.Click(bar, "Copy");
        var clipboard = TopLevel.GetTopLevel(view)!.Clipboard!;
        await Interface.UntilAsync(() => clipboard.TryGetTextAsync().IsCompleted);
        await Assert.That(await clipboard.TryGetTextAsync()).Contains("The disk is full.");
        Interface.Click(bar, "Dismiss message");
        await Interface.UntilAsync(() => !bar.IsVisible);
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
        await Interface.UntilAsync(() => HasText("Exporting"));
        await Assert.That(Interface.Find<ProgressBar>(bar).IsEffectivelyVisible).IsTrue();
        await Assert.That(HasText(OlderWork)).IsFalse();
        Interface.Click(bar, "Cancel: Exporting");
        await Assert.That((await second).Succeeded).IsFalse();
        await Interface.UntilAsync(() => HasText(OlderWork));
        Interface.Click(bar, $"Cancel: {OlderWork}");
        await Assert.That((await first).Succeeded).IsFalse();
        await Interface.UntilAsync(() => work.Items.Value.Count == 0);

        static async Task<bool> WaitAsync(CancellationToken token)
        {
            await Task.Delay(Timeout.Infinite, token);
            return true;
        }

        bool HasText(string text)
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
    });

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

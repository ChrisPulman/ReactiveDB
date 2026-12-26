// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Runs one calculation at a time and shows its progress, a button that stops it, and a sentence about its result.</summary>
internal sealed class WorkLine : DockPanel, IDisposable
{
    /// <summary>Text while a calculation reports nothing.</summary>
    private const string Waiting = "Reading…";

    /// <summary>Time without a message about progress.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(100);

    /// <summary>Sentence or progress.</summary>
    private readonly TextBlock _note = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Stops the present calculation.</summary>
    private readonly Button _cancel;

    /// <summary>View that shows the results.</summary>
    private readonly Control _view;

    /// <summary>Moves the keyboard to the content of the view.</summary>
    private readonly Action _focus;

    /// <summary>Present calculation, or null.</summary>
    private CancellationTokenSource? _work;

    /// <summary>Latest progress.</summary>
    private string _progress = Waiting;

    /// <summary>Whether the keyboard was in the view when something was focused for the last time.</summary>
    private bool _hadKeyboard;

    /// <summary>Initializes a new instance of the <see cref="WorkLine"/> class.</summary>
    /// <param name="view">View that shows the results.</param>
    /// <param name="focus">Moves the keyboard to the content of the view.</param>
    private WorkLine(Control view, Action focus)
    {
        _view = view;
        _focus = focus;
        _cancel = Build.Action("Cancel", "Stop the calculation (Esc)", () => _ = Cancel());
    }

    /// <summary>Gets or sets the sentence about the result.</summary>
    internal string Text
    {
        get => _note.Text ?? string.Empty;
        set => _note.Text = value;
    }

    /// <summary>Gets a value indicating whether a calculation runs.</summary>
    internal bool IsBusy => _work is not null;

    /// <summary>Gets a value indicating whether the user has stopped the latest calculation.</summary>
    internal bool IsStopped { get; private set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        _work?.Cancel();
        _work?.Dispose();
        _work = null;
    }

    /// <summary>Creates the line.</summary>
    /// <param name="view">View that shows the results.</param>
    /// <param name="focus">Moves the keyboard to the content of the view.</param>
    /// <returns>An empty line.</returns>
    internal static WorkLine Create(Control view, Action focus)
    {
        var line = new WorkLine(view, focus) { HorizontalSpacing = Build.Gap };
        line._note.FontSize = ChartFont.Small;
        line._note.VerticalAlignment = VerticalAlignment.Center;
        line._cancel.IsVisible = false;

        // A calculation can start before the view is visible, and the user comes into it while it runs.
        view.AddHandler(GotFocusEvent, (_, _) => line._hadKeyboard = true, RoutingStrategies.Bubble, true);
        AutomationProperties.SetLiveSetting(line._note, AutomationLiveSetting.Polite);
        line.Children.Add(Build.Docked(line._cancel, Dock.Right));
        line.Children.Add(line._note);
        return line;
    }

    /// <summary>Stops the present calculation.</summary>
    /// <returns>Whether one was running.</returns>
    internal bool Cancel()
    {
        _work?.Cancel();
        return IsBusy;
    }

    /// <summary>Starts a calculation and stops the earlier one.</summary>
    /// <param name="work">Calculation that starts on the thread of the interface.</param>
    /// <returns>A task that completes with the calculation. Errors are shown in the line.</returns>
    internal async Task RunAsync(Func<IProgress<WorkProgress>, CancellationToken, Task> work)
    {
        var earlier = _work;
        var source = new CancellationTokenSource();
        var token = source.Token;
        (_work, IsStopped) = (source, false);
        _progress = Waiting;
        _hadKeyboard = FocusFinder.IsWithin(_view) || (_hadKeyboard && earlier is not null);
        using var late = DispatcherTimer.RunOnce(() => Announce(source), Patience);
        var progress = new Progress<WorkProgress>(value =>
        {
            if (!ReferenceEquals(_work, source))
            {
                return;
            }

            _progress = value.Text is { } text ? $"Reading, {text}" : Waiting;
            if (_cancel.IsVisible)
            {
                Announce(source);
            }

            KeepKeyboard();
        });
        try
        {
            if (earlier is not null)
            {
                await earlier.CancelAsync();
                earlier.Dispose();
            }

            var running = work(progress, token);
            KeepKeyboard();
            await running;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer calculation writes its own sentence.
            var isLatest = ReferenceEquals(_work, source);
            IsStopped |= isLatest;
            Text = isLatest ? "Canceled." : Text;
        }
        catch (Exception exception)
        {
            Text = ErrorText.For(exception);
        }
        finally
        {
            Finish(source);
        }
    }

    /// <summary>Shows the progress of a calculation that takes longer.</summary>
    /// <param name="source">Calculation.</param>
    private void Announce(CancellationTokenSource source)
    {
        if (!ReferenceEquals(_work, source))
        {
            return;
        }

        _cancel.IsVisible = true;
        Text = _progress;
    }

    /// <summary>Removes the finished calculation.</summary>
    /// <param name="source">Calculation.</param>
    private void Finish(CancellationTokenSource source)
    {
        if (!ReferenceEquals(_work, source))
        {
            return;
        }

        _work = null;
        source.Dispose();
        _cancel.IsVisible = false;
        KeepKeyboard();
    }

    /// <summary>Moves the keyboard to the content when the focused control has disappeared, for example the button that started or stopped the calculation.</summary>
    private void KeepKeyboard()
    {
        if (FocusFinder.Current(_view) is not (null or TopLevel))
        {
            _hadKeyboard = FocusFinder.IsWithin(_view);
            return;
        }

        if (_hadKeyboard)
        {
            _focus();
        }
    }
}

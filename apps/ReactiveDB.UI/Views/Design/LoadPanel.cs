// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Shows content that is read from a source. While it is read there is a message, and after a failure the error with a button that tries again.</summary>
/// <typeparam name="T">Data that the content needs.</typeparam>
/// <param name="activity">Message while the data is read.</param>
/// <param name="read">Reads the data on a worker thread and reports its progress.</param>
/// <param name="show">Creates or updates the content, and returns it.</param>
/// <param name="report">Receives the error when the data could not be read again below content that stays visible.</param>
internal sealed class LoadPanel<T>(string activity, Func<IProgress<WorkProgress>, CancellationToken, Task<T>> read, Func<T, Control> show, Action<Exception> report) : IAsyncDisposable
    where T : class
{
    /// <summary>Space around messages.</summary>
    private const double MessageMargin = 16;

    /// <summary>Current read, or null.</summary>
    private CancellationTokenSource? _loading;

    /// <summary>Whether the panel is no longer used.</summary>
    private bool _isClosed;

    /// <summary>Content of the latest successful read, or null.</summary>
    private Control? _content;

    /// <summary>Moves the focus into the content, or null when nobody asked for it.</summary>
    private Action? _focus;

    /// <summary>Gets the control.</summary>
    internal Panel View { get; } = new();

    /// <summary>Gets a value indicating whether reading can take so long that there is a button to cancel it.</summary>
    internal bool IsLong { get; init; }

    /// <summary>Gets a value indicating whether the content is visible.</summary>
    internal bool HasContent => _content is not null && View.Children.Contains(_content);

    /// <summary>Gets a value indicating whether the content stays visible while it is read again, so that the user may be working in it.</summary>
    private bool KeepsContent => HasContent && !IsLong;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _isClosed = true;
        if (_loading is null)
        {
            return;
        }

        await _loading.CancelAsync();
        _loading.Dispose();
        _loading = null;
    }

    /// <summary>Moves the focus into the content. The panel itself has it until the content appears.</summary>
    /// <param name="focus">Moves the focus inside the content.</param>
    internal void Focus(Action focus)
    {
        _focus = focus;
        if (HasContent)
        {
            focus();
        }
        else if (!FocusFinder.IsWithin(View))
        {
            View.Focusable = true;
            _ = View.Focus();
        }
    }

    /// <summary>Reads the data. A newer read replaces an older one.</summary>
    /// <returns>Completion of the read. Failures are shown.</returns>
    internal async Task LoadAsync()
    {
        if (_isClosed)
        {
            return;
        }

        var previous = _loading;
        var source = new CancellationTokenSource();
        _loading = source;
        var token = source.Token;
        if (previous is not null)
        {
            await previous.CancelAsync();
            previous.Dispose();
        }

        var progress = KeepsContent ? new Progress<WorkProgress>() : ShowActivity(source);
        try
        {
            var data = await Task.Run(() => read(progress, token), token);
            if (!token.IsCancellationRequested)
            {
                ShowContent(show(data));
            }
        }
        catch (Exception error)
        {
            if (_isClosed || !ReferenceEquals(_loading, source))
            {
                return;
            }

            if (KeepsContent)
            {
                report(error);
                return;
            }

            ShowError(token.IsCancellationRequested ? new InputException("Reading was canceled.") : error);
        }
    }

    /// <summary>Shows what is read.</summary>
    /// <param name="source">Cancels the read.</param>
    /// <returns>Receives the progress.</returns>
    private Progress<WorkProgress> ShowActivity(CancellationTokenSource source)
    {
        var text = Build.Text(activity, Palette.Muted);
        var layout = new StackPanel { Spacing = MessageMargin };
        layout.Children.Add(text);
        if (IsLong)
        {
            layout.Children.Add(Build.Row(Build.Action("Cancel", "Stop reading", () => _ = source.CancelAsync())));
        }

        AutomationProperties.SetName(View, activity);
        _ = Show(layout);
        return new(progress => text.Text = progress.Text ?? activity);
    }

    /// <summary>Shows the content and keeps the focus when it was visible before.</summary>
    /// <param name="content">Content.</param>
    private void ShowContent(Control content)
    {
        _content = content;
        if (HasContent)
        {
            return;
        }

        var hadFocus = Replace(content);
        View.Focusable = false;
        if (hadFocus)
        {
            _focus?.Invoke();
        }
    }

    /// <summary>Shows why the data could not be read.</summary>
    /// <param name="error">Error.</param>
    private void ShowError(Exception error)
    {
        var panel = new ErrorPanel();
        panel.Show(ErrorText.Describe(error, null), null);
        var layout = new StackPanel();
        var retry = Build.Action("Try again", "Read it again", () => _ = LoadAsync());
        layout.Children.AddRange([panel, Build.Row(retry)]);
        if (Show(layout))
        {
            _ = retry.Focus();
        }
    }

    /// <summary>Replaces the content with a message.</summary>
    /// <param name="message">Message.</param>
    /// <returns>Whether the focus was inside the panel, which has it now.</returns>
    private bool Show(Control message)
    {
        message.Margin = new(MessageMargin);
        if (!Replace(message))
        {
            return false;
        }

        View.Focusable = true;
        return View.Focus();
    }

    /// <summary>Replaces what the panel shows.</summary>
    /// <param name="content">Content or message.</param>
    /// <returns>Whether the focus was inside the panel.</returns>
    private bool Replace(Control content)
    {
        var hadFocus = FocusFinder.IsWithin(View);
        View.Children.Clear();
        View.Children.Add(content);
        View.UpdateLayout();
        return hadFocus;
    }
}

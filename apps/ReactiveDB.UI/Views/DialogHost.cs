// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Shows one dialog over the main view, which also works on platforms without child windows.</summary>
internal sealed class DialogHost : Panel
{
    /// <summary>Largest dialog width.</summary>
    private const double DialogWidth = 520;

    /// <summary>Space inside a dialog.</summary>
    private const double DialogPadding = 20;

    /// <summary>Rounded corner size.</summary>
    private const double Corner = 8;

    /// <summary>Title text size.</summary>
    private const double TitleSize = 18;

    /// <summary>Space between dialog sections.</summary>
    private const double SectionGap = 14;

    /// <summary>Closes the current dialog.</summary>
    private Action? _dismiss;

    /// <summary>Gets a value indicating whether a dialog is open.</summary>
    internal bool IsOpen => IsVisible;

    /// <summary>Creates a hidden host.</summary>
    /// <returns>The host.</returns>
    internal static DialogHost Create()
    {
        var host = new DialogHost { IsVisible = false, Focusable = true };
        KeyboardNavigation.SetTabNavigation(host, KeyboardNavigationMode.Cycle);
        return Build.Paint(host, BackgroundProperty, Palette.Scrim);
    }

    /// <summary>Shows a dialog until it is dismissed or its action succeeds.</summary>
    /// <param name="title">Title.</param>
    /// <param name="body">Content.</param>
    /// <param name="action">Primary action name, or null for information.</param>
    /// <param name="submit">Primary action. Failures are shown in the dialog so that input can be corrected.</param>
    /// <returns>Whether the action succeeded.</returns>
    internal async Task<bool> ShowAsync(string title, Control body, string? action, Func<CancellationToken, Task>? submit)
    {
        if (IsVisible)
        {
            return false;
        }

        using var closing = new CancellationTokenSource();
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _dismiss = () => completion.TrySetResult(false);
        var card = CreateCard(title, body, action, submit is null ? null : () => submit(closing.Token), completion);
        Children.Add(card);
        IsVisible = true;
        var first = body as InputElement;
        _ = first is { Focusable: true } ? first.Focus() : card.Focus();
        var result = await completion.Task;
        await closing.CancelAsync();
        _dismiss = null;
        IsVisible = false;
        Children.Clear();
        return result;
    }

    /// <summary>Closes the dialog without applying it.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Dismiss() => _dismiss?.Invoke();

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is not Key.Escape)
        {
            return;
        }

        Dismiss();
        e.Handled = true;
    }

    /// <summary>Runs the primary action while keeping the dialog responsive.</summary>
    /// <param name="primary">Pressed button.</param>
    /// <param name="body">Inputs disabled while the action runs.</param>
    /// <param name="status">Failure text.</param>
    /// <param name="progress">Progress indicator.</param>
    /// <param name="submit">Primary action.</param>
    /// <param name="completion">Dialog result.</param>
    /// <returns>Completion of the action.</returns>
    private async Task SubmitAsync(
        Button primary,
        Control body,
        TextBlock status,
        ProgressBar progress,
        Func<Task> submit,
        TaskCompletionSource<bool> completion)
    {
        // A disabled control loses the keyboard, so the host keeps it while the action runs and Escape still cancels.
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as InputElement;
        _ = Focus();
        primary.IsEnabled = false;
        body.IsEnabled = false;
        status.IsVisible = false;
        progress.IsVisible = true;
        try
        {
            await submit();
            _ = completion.TrySetResult(true);
        }
        catch (Exception error)
        {
            status.Text = ErrorText.For(error);
            status.IsVisible = true;
        }
        finally
        {
            primary.IsEnabled = true;
            body.IsEnabled = true;
            progress.IsVisible = false;
        }

        _ = focused?.Focus();
    }

    /// <summary>Creates the dialog surface.</summary>
    /// <param name="title">Title.</param>
    /// <param name="body">Content.</param>
    /// <param name="action">Primary action name.</param>
    /// <param name="submit">Primary action.</param>
    /// <param name="completion">Dialog result.</param>
    /// <returns>The surface.</returns>
    private Border CreateCard(string title, Control body, string? action, Func<Task>? submit, TaskCompletionSource<bool> completion)
    {
        var heading = Build.Label(title);
        heading.FontSize = TitleSize;
        heading.FontWeight = FontWeight.SemiBold;
        var status = Build.Label(string.Empty, Palette.Danger);
        status.TextWrapping = TextWrapping.Wrap;
        status.IsVisible = false;
        var progress = new ProgressBar { IsIndeterminate = true, IsVisible = false };
        var close = Build.Action(submit is null ? "Close" : "Cancel", "Close this dialog (Esc)", Dismiss);
        var buttons = Build.Row(close);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var content = new StackPanel { Spacing = SectionGap };
        content.Children.AddRange([heading, body, status, progress, buttons]);
        if (submit is not null)
        {
            var primary = Build.Action(action ?? "OK", action ?? "OK", static () => { });
            primary.Classes.Add("accent");
            primary.IsDefault = true;
            primary.Click += (_, _) => _ = SubmitAsync(primary, body, status, progress, submit, completion);
            buttons.Children.Insert(0, primary);
        }

        var card = new Border
        {
            Child = new ScrollViewer { Content = content },
            Width = DialogWidth,
            Padding = new(DialogPadding),
            Margin = new(DialogPadding),
            CornerRadius = new(Corner),
            BorderThickness = new(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Focusable = true,
        };
        _ = Build.Paint(card, Border.BackgroundProperty, Palette.Chrome);
        return Build.Paint(card, Border.BorderBrushProperty, Palette.Line);
    }
}

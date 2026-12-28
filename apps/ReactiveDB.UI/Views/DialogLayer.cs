// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Views;

/// <summary>One dialog above the application, with a scrolling body and buttons that stay visible.</summary>
internal sealed class DialogLayer : Panel
{
    /// <summary>Largest width of an ordinary dialog.</summary>
    private const double NormalWidth = 520;

    /// <summary>Largest width of a wide dialog.</summary>
    private const double LargeWidth = 900;

    /// <summary>Space inside a dialog.</summary>
    private const double CardPadding = 18;

    /// <summary>Space between a dialog and the window.</summary>
    private const double CardMargin = 12;

    /// <summary>Rounded corner size.</summary>
    private const double Corner = 8;

    /// <summary>Title text size.</summary>
    private const double TitleSize = 18;

    /// <summary>Space between dialog sections.</summary>
    private const double SectionGap = 12;

    /// <summary>Space reserved for the scroll bar, which is a part of the space inside the dialog.</summary>
    private const double ScrollGap = 14;

    /// <summary>Largest height of a failure text before it scrolls.</summary>
    private const double StatusHeight = 90;

    /// <summary>Lines of a title.</summary>
    private const int TitleLines = 2;

    /// <summary>Row of the failure and progress.</summary>
    private const int StateRow = 2;

    /// <summary>Row of the buttons.</summary>
    private const int ButtonRow = 3;

    /// <summary>Time between progress updates.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Completes when the dialog disappears.</summary>
    private readonly TaskCompletionSource _closing = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Dialog result, which follows the end of a running action.</summary>
    private readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Content disabled while the action runs.</summary>
    private readonly Control _body;

    /// <summary>Failure text, which can be selected and copied.</summary>
    private readonly SelectableTextBlock _failure = new() { TextWrapping = TextWrapping.Wrap };

    /// <summary>Scrolls a long failure text.</summary>
    private readonly ScrollViewer _failureArea = new() { MaxHeight = StatusHeight, IsVisible = false };

    /// <summary>Progress indicator.</summary>
    private readonly ProgressBar _progress = new() { IsVisible = false, Maximum = 1 };

    /// <summary>Progress description.</summary>
    private readonly TextBlock _activity = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Follows the availability of the primary action.</summary>
    private IDisposable? _ready;

    /// <summary>Whether the primary action is available.</summary>
    private bool _isReady = true;

    /// <summary>Primary button, or null for information.</summary>
    private Button? _primary;

    /// <summary>Closing button.</summary>
    private Button? _close;

    /// <summary>Running action, or null.</summary>
    private WorkItem? _running;

    /// <summary>Moves the keyboard to the first input, or null for the first control.</summary>
    private Action? _start;

    /// <summary>Whether the keyboard starts on the closing button.</summary>
    private bool _startsOnClose;

    /// <summary>Whether the keyboard starts on no button, because the user can be typing elsewhere.</summary>
    private bool _isLate;

    /// <summary>Whether the Escape key was pressed before the user had chosen a control of this dialog.</summary>
    private bool _isWarned;

    /// <summary>Whether the closing button ignores the Enter key, which can still belong to the action that it has started.</summary>
    private bool _guardsEnter;

    /// <summary>Whether the user has moved to the closing button while the action runs, so that the keyboard stays there when it fails.</summary>
    private bool _staysOnClose;

    /// <summary>What the running action is called, and what is lost when it stops.</summary>
    private WorkRequest _request = new(string.Empty);

    /// <summary>Initializes a new instance of the <see cref="DialogLayer"/> class.</summary>
    /// <param name="body">Content.</param>
    private DialogLayer(Control body) => _body = body;

    /// <summary>Gets the moment when the dialog disappears. A canceled action can still be running then.</summary>
    internal Task Closed => _closing.Task;

    /// <summary>Gets the result: whether the action succeeded. It is final only after the action has ended.</summary>
    internal Task<bool> Completion => _completion.Task;

    /// <summary>Gets the running action, or null.</summary>
    internal WorkItem? Running => _running;

    /// <summary>Gets a value indicating whether the user has pressed Enter while the action ran, so that the next press can come after the dialog has closed.</summary>
    internal bool IsPressedAgain { get; private set; }

    /// <summary>Gets or sets the moment in which the dialog appeared, among the keys and clicks of the user.</summary>
    internal long Opened { get; set; }

    /// <summary>Gets or sets the place that had the keyboard before the dialog, or null.</summary>
    internal FocusPlace? Previous { get; set; }

    /// <summary>Gets or sets the action that receives the failure of an action whose dialog is closed.</summary>
    internal Action<Exception>? Report { get; set; }

    /// <summary>Creates a dialog with a title and buttons.</summary>
    /// <param name="title">Title.</param>
    /// <param name="body">Content.</param>
    /// <param name="action">Primary action name, or null for information.</param>
    /// <param name="submit">Primary action. Failures are shown in the dialog so that input can be corrected.</param>
    /// <param name="options">Appearance.</param>
    /// <returns>The layer.</returns>
    internal static DialogLayer Create(
        string title,
        Control body,
        string? action,
        Func<IProgress<WorkProgress>, CancellationToken, Task>? submit,
        DialogOptions options)
    {
        var layer = new DialogLayer(body) { _startsOnClose = options.StartsOnClose, _start = options.Start, _request = new(title) { Loss = options.Loss } };
        var heading = Build.Label(title);
        heading.FontSize = TitleSize;
        heading.FontWeight = FontWeight.SemiBold;
        heading.TextWrapping = TextWrapping.Wrap;
        heading.MaxLines = TitleLines;
        heading.Margin = new(0, 0, ScrollGap, SectionGap);
        AutomationProperties.SetHeadingLevel(heading, 1);
        var content = new Grid { RowDefinitions = new("Auto,*,Auto,Auto") };
        content.Children.Add(heading);
        body.Margin = new(0, 0, ScrollGap, 0);
        content.Children.Add(Build.Placed(new ScrollViewer { Content = body, Focusable = false }, 1, 0));
        content.Children.Add(Build.Placed(layer.CreateState(), StateRow, 0));
        content.Children.Add(Build.Placed(layer.CreateButtons(action, submit, options), ButtonRow, 0));
        var card = CreateCard(content, title, options.IsWide);
        card.Padding = new(CardPadding, CardPadding, CardPadding - ScrollGap, CardPadding);
        layer.Children.Add(card);
        return Cover(layer, title, options.IsLate);
    }

    /// <summary>Creates a panel near the top of the window that closes when the user clicks beside it.</summary>
    /// <param name="panel">Complete content.</param>
    /// <param name="name">Accessible name.</param>
    /// <param name="isLate">Whether the user has continued with something else, so that the keyboard starts on no control.</param>
    /// <returns>The layer.</returns>
    internal static DialogLayer CreatePanel(Control panel, string name, bool isLate)
    {
        var layer = new DialogLayer(panel);
        layer._activity.IsVisible = false;
        var content = new DockPanel();
        content.Children.Add(Build.Docked(layer._activity, Dock.Bottom));
        content.Children.Add(panel);
        var card = CreateCard(content, name, false);
        card.Padding = new(Build.Gap);
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Margin = new(CardMargin, CardMargin + CardPadding, CardMargin, CardMargin);
        layer.Children.Add(card);
        layer.PointerPressed += (_, e) =>
        {
            if (ReferenceEquals(e.Source, layer))
            {
                layer.Finish(false);
            }
        };
        return Cover(layer, name, isLate);
    }

    /// <summary>Closes the layer. The result of an action that is still running follows when it has ended, so that its outcome is not lost.</summary>
    /// <param name="result">Whether the action succeeded.</param>
    internal void Finish(bool result)
    {
        _ = _closing.TrySetResult();
        if (_running is null)
        {
            _ = _completion.TrySetResult(result);
        }
    }

    /// <summary>Cancels a running action, or closes the dialog without applying it. A second request closes a dialog whose action does not stop.</summary>
    internal void Dismiss()
    {
        if (_running is not { IsCanceling: false } running)
        {
            Finish(false);
            return;
        }

        running.Cancel();
        _activity.Text = "Canceling…";
    }

    /// <summary>Enables or disables the keys of the primary button, which only the topmost dialog uses.</summary>
    /// <param name="active">Whether this dialog is topmost.</param>
    internal void SetActive(bool active)
    {
        IsHitTestVisible = active;
        _primary?.IsDefault = active && !_isLate;
    }

    /// <summary>Hides the failure of the primary action.</summary>
    internal void ClearFailure() => _failureArea.IsVisible = false;

    /// <summary>Moves the keyboard to the closing button.</summary>
    internal void FocusClose() => _ = _close?.Focus(NavigationMethod.Tab);

    /// <summary>Moves the keyboard into the dialog.</summary>
    internal void FocusFirst()
    {
        // Controls inside the scroll viewer join the visual tree during layout, and only then can they take the keyboard.
        UpdateLayout();
        if (_isLate)
        {
            _ = Focus();
            return;
        }

        if (_start is not null)
        {
            _start();
            return;
        }

        // Without an input, a harmless action is the answer to the Enter key.
        if (!_startsOnClose && (FocusFinder.FocusInput(_body) || _primary?.Focus(NavigationMethod.Tab) is true))
        {
            return;
        }

        _ = _close?.Focus(NavigationMethod.Tab);
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key is not Key.Escape)
        {
            return;
        }

        e.Handled = true;
        if (_isLate && !_isWarned && ReferenceEquals(e.Source, this))
        {
            // The key can have been meant for the list of suggestions of an editor.
            _isWarned = true;
            _activity.Text = $"Press Esc again to {(_primary is null ? "close this" : "cancel")}.";
            _activity.IsVisible = true;
            return;
        }

        Dismiss();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _ready?.Dispose();
        _running?.Cancel();
    }

    /// <summary>Covers the view behind a dialog, keeps the Tab key inside and decides what the first keys do.</summary>
    /// <param name="layer">Dialog.</param>
    /// <param name="name">Accessible name.</param>
    /// <param name="isLate">Whether the keyboard starts on no control.</param>
    /// <returns>The same dialog.</returns>
    private static DialogLayer Cover(DialogLayer layer, string name, bool isLate)
    {
        layer._isLate = isLate;
        layer.Focusable = isLate;
        AutomationProperties.SetName(layer, isLate ? name : null);
        KeyboardNavigation.SetIsTabStop(layer, false);
        layer.AddHandler(KeyDownEvent, layer.OnFirstKey, RoutingStrategies.Tunnel);
        layer.AddHandler(GotFocusEvent, layer.OnEntered, handledEventsToo: true);
        KeyboardNavigation.SetTabNavigation(layer, KeyboardNavigationMode.Cycle);
        return Build.Paint(layer, BackgroundProperty, Palette.Scrim);
    }

    /// <summary>Creates the dialog surface.</summary>
    /// <param name="content">Content.</param>
    /// <param name="name">Accessible name.</param>
    /// <param name="wide">Whether the larger width applies.</param>
    /// <returns>The surface.</returns>
    private static Border CreateCard(Control content, string name, bool wide)
    {
        var card = new Border
        {
            Child = content,
            MaxWidth = wide ? LargeWidth : NormalWidth,
            Padding = new(CardPadding),
            Margin = new(CardMargin),
            CornerRadius = new(Corner),
            BorderThickness = new(1),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(card, name);
        AutomationProperties.SetControlTypeOverride(card, Avalonia.Automation.Peers.AutomationControlType.Window);
        _ = Build.Paint(card, Border.BackgroundProperty, Palette.Chrome);
        return Build.Paint(card, Border.BorderBrushProperty, Palette.Border);
    }

    /// <summary>Turns a late dialog into an ordinary one as soon as the user has gone to one of its controls. Enter then applies it.</summary>
    /// <param name="sender">Dialog.</param>
    /// <param name="e">Control with the keyboard.</param>
    private void OnEntered(object? sender, FocusChangedEventArgs e)
    {
        if (!_isLate || ReferenceEquals(e.Source, this))
        {
            return;
        }

        _isLate = false;
        Focusable = false;
        _activity.IsVisible = _running is not null;
        SetActive(IsHitTestVisible);
    }

    /// <summary>
    /// Applies the dialog with Ctrl+Enter from every field, and with Enter from a check box or a choice, which would only use the key up. The closing button keeps its key.
    /// </summary>
    /// <param name="sender">Dialog.</param>
    /// <param name="e">Key details.</param>
    private void OnFirstKey(object? sender, KeyEventArgs e)
    {
        if (IsKept(e))
        {
            return;
        }

        // Enter alone starts a new line in a long text.
        var applies = e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta || (e is { KeyModifiers: KeyModifiers.None, Source: CheckBox or RadioButton } && _primary is { IsDefault: true });
        if (e.Key is not Key.Enter || !applies || ReferenceEquals(e.Source, _close) || _primary is not { IsEffectivelyEnabled: true } primary)
        {
            return;
        }

        primary.RaiseEvent(new(Button.ClickEvent));
        e.Handled = true;
    }

    /// <summary>Handles keys that must not apply or cancel anything, because they were meant for something else.</summary>
    /// <param name="e">Key details.</param>
    /// <returns>Whether the key cannot apply the dialog.</returns>
    private bool IsKept(KeyEventArgs e)
    {
        if (_running is not null && ReferenceEquals(e.Source, _close))
        {
            // The Enter key is easily pressed twice or held too long. It must not cancel the action that it has started.
            _guardsEnter &= e.Key is Key.Enter or Key.LeftCtrl or Key.RightCtrl or Key.LWin or Key.RWin;
            _staysOnClose |= e.Key is Key.Tab;
            e.Handled = _guardsEnter && e.Key is Key.Enter;
            IsPressedAgain |= e.Handled;
            return true;
        }

        if (!_isLate || !ReferenceEquals(e.Source, this))
        {
            return false;
        }

        LeaveLayer(e);
        return true;
    }

    /// <summary>Moves the keyboard from the dialog itself to its first or last control. The dialog is not one of its own tab stops, so they have to be found here.</summary>
    /// <param name="e">Key details.</param>
    private void LeaveLayer(KeyEventArgs e)
    {
        if (e.Key is Key.Tab)
        {
            e.Handled = (e.KeyModifiers is KeyModifiers.Shift && _close?.Focus(NavigationMethod.Tab) is true) || FocusFinder.Focus(this);
        }
    }

    /// <summary>Creates the failure and progress area.</summary>
    /// <returns>The panel, which takes no space while it is empty.</returns>
    private StackPanel CreateState()
    {
        _failureArea.Content = Build.Paint(_failure, TextBlock.ForegroundProperty, Palette.Danger);
        _failureArea.Margin = new(0, SectionGap, 0, 0);
        AutomationProperties.SetLiveSetting(_failure, AutomationLiveSetting.Assertive);
        _body.AddHandler(TextBox.TextChangedEvent, (_, change) => HideFailure(change));
        _body.AddHandler(Avalonia.Controls.Primitives.SelectingItemsControl.SelectionChangedEvent, (_, change) => HideFailure(change));
        _body.AddHandler(Avalonia.Controls.Primitives.ToggleButton.IsCheckedChangedEvent, (_, change) => HideFailure(change));
        _progress.Margin = new(0, SectionGap, 0, 0);
        _activity.IsVisible = false;
        var state = new StackPanel { Spacing = Build.Gap, Margin = new(0, 0, ScrollGap, 0) };
        state.Children.AddRange([_failureArea, _progress, _activity]);
        return state;
    }

    /// <summary>Creates the buttons.</summary>
    /// <param name="action">Primary action name.</param>
    /// <param name="submit">Primary action.</param>
    /// <param name="options">Appearance.</param>
    /// <returns>The button row.</returns>
    private DockPanel CreateButtons(string? action, Func<IProgress<WorkProgress>, CancellationToken, Task>? submit, DialogOptions options)
    {
        _close = Build.Action(submit is null ? "Close" : "Cancel", "Close this dialog (Esc)", Dismiss);
        var main = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = Build.Gap };
        if (submit is not null)
        {
            // The text is shown as it is: an underscore is part of a name, and a long name must not push the other button out of the dialog.
            _primary = Build.Action(action ?? "OK", action ?? "OK", () => _ = SubmitAsync(submit));
            _primary.ContentTemplate = new FuncDataTemplate<string>(static (text, _) => new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis });
            _primary.IsDefault = true;
            AutomationProperties.SetName(_primary, action ?? "OK");
            Build.Emphasize(_primary, options.IsDanger);
            _ready = options.Ready?.Subscribe(ready =>
            {
                _isReady = ready;
                _primary.IsEnabled = ready && _running is null;
            });
            main.Children.Add(_primary);
        }

        main.Children.Add(Build.Placed(_close, 0, 1));
        foreach (var button in options.Extra)
        {
            // The message of an earlier attempt would contradict the result of another action.
            button.AddHandler(Button.ClickEvent, (_, _) => _failureArea.IsVisible = false);
        }

        var buttons = new DockPanel { Margin = new(0, SectionGap, ScrollGap, 0), HorizontalSpacing = Build.Gap };
        buttons.Children.Add(Build.Docked(main, Dock.Right));
        buttons.Children.Add(Build.Row([.. options.Extra]));
        return buttons;
    }

    /// <summary>Runs the primary action while the dialog stays responsive.</summary>
    /// <param name="submit">Primary action.</param>
    /// <returns>Completion of the action.</returns>
    private async Task SubmitAsync(Func<IProgress<WorkProgress>, CancellationToken, Task> submit)
    {
        if (_running is not null || !_isReady)
        {
            return;
        }

        // A disabled control loses the keyboard, so the closing button keeps it while the action runs.
        var focused = FocusFinder.Current(this);
        using var item = new WorkItem(_request);
        var timer = new DispatcherTimer(RefreshInterval, DispatcherPriority.Background, (_, _) => ShowProgress(item));
        var succeeded = false;
        SetRunning(item);
        timer.Start();
        try
        {
            await submit(item, item.Token);
            succeeded = true;
        }
        catch (Exception error)
        {
            ShowFailure(error, item.IsCanceling);
        }
        finally
        {
            timer.Stop();
            SetRunning(null);
        }

        if (succeeded || Closed.IsCompleted)
        {
            Finish(succeeded);
        }

        // Validation can move the keyboard to the field that needs attention. A button that is held down would lose its click.
        if (ReferenceEquals(FocusFinder.Current(this), _close) && !_staysOnClose && !_close!.IsPressed)
        {
            _ = focused?.Focus();
        }
    }

    /// <summary>Shows why the action has ended, in the status bar when the dialog was closed before. A canceled action can say what it left behind.</summary>
    /// <param name="error">Failure.</param>
    /// <param name="isCanceled">Whether the user has canceled the action.</param>
    private void ShowFailure(Exception error, bool isCanceled)
    {
        var isSilent = isCanceled && error is not InputException;
        _failure.Text = isSilent ? "Canceled." : ErrorText.For(error);
        _failureArea.IsVisible = true;
        if (Closed.IsCompleted && !isSilent)
        {
            Report?.Invoke(error);
        }
    }

    /// <summary>Hides the failure of the earlier input while the user corrects it. Values that the dialog sets itself keep it.</summary>
    /// <param name="change">Changed input.</param>
    private void HideFailure(RoutedEventArgs change)
    {
        if (change.Source is Control { IsKeyboardFocusWithin: true } or ComboBox { IsDropDownOpen: true })
        {
            _failureArea.IsVisible = false;
        }
    }

    /// <summary>Changes which parts are available.</summary>
    /// <param name="item">Running action, or null.</param>
    private void SetRunning(WorkItem? item)
    {
        var running = item is not null;
        _running = item;
        _guardsEnter = running;
        if (running)
        {
            _staysOnClose = false;
            _ = _close!.Focus();
            _failureArea.IsVisible = false;
            _activity.Text = string.Empty;
        }

        _primary!.IsEnabled = !running && _isReady;
        _body.IsEnabled = !running;
        _progress.IsVisible = running;
        _progress.IsIndeterminate = true;
        _activity.IsVisible = running;
    }

    /// <summary>Shows the progress of the running action.</summary>
    /// <param name="item">Running action.</param>
    private void ShowProgress(WorkItem item)
    {
        if (item.IsCanceling)
        {
            return;
        }

        var progress = item.Progress;
        _progress.IsIndeterminate = progress?.Fraction is null;
        _progress.Value = progress?.Fraction ?? 0;
        _activity.Text = progress?.Text is { } text ? $"{text}, {StatusText.Duration(item.Elapsed)}" : StatusText.Duration(item.Elapsed);
    }
}

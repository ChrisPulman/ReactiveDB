// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Views;

/// <summary>Shows dialogs over the main view, which also works on platforms without child windows. A dialog can open another one above itself.</summary>
internal sealed class DialogHost : Panel
{
    /// <summary>Space between the text and the confirmation input.</summary>
    private const double FieldGap = 12;

    /// <summary>Open dialogs, topmost last.</summary>
    private readonly List<DialogLayer> _layers = [];

    /// <summary>Dialogs whose result is not final, among them closed ones with an action that still ends.</summary>
    private readonly List<DialogLayer> _pending = [];

    /// <summary>Tells whether the user has continued with something else since a dialog was asked for.</summary>
    private readonly UserSteps _steps;

    /// <summary>Ignores a key that was meant for a dialog that has just closed.</summary>
    private readonly KeyGuard _keys;

    /// <summary>Whether the window closes, so that nobody can use what an action has opened.</summary>
    private bool _isEnding;

    /// <summary>Control of a dialog that had the keyboard last, or null.</summary>
    private InputElement? _latest;

    /// <summary>Completes when the last dialog closes, or null while nobody waits for it.</summary>
    private TaskCompletionSource? _closing;

    /// <summary>Initializes a new instance of the <see cref="DialogHost"/> class.</summary>
    /// <param name="steps">Keys and clicks of the user.</param>
    private DialogHost(UserSteps steps)
    {
        _steps = steps;
        _keys = KeyGuard.Create(this);
    }

    /// <summary>Gets a value indicating whether a dialog is open.</summary>
    internal bool IsOpen => _layers.Count != 0;

    /// <summary>Gets or sets the content behind the dialogs. It ignores the mouse at once, because a second click can arrive before the first picture of a dialog.</summary>
    internal InputElement? Behind { get; set; }

    /// <summary>Gets or sets the action that places the keyboard when the control that had it before the dialog is gone.</summary>
    internal Action? FocusFallback { get; set; }

    /// <summary>Gets or sets the action that receives the failure of an action whose dialog is closed.</summary>
    internal Action<Exception>? Report { get; set; }

    /// <summary>Gets or sets the time that people need to notice that a dialog has closed by itself.</summary>
    internal TimeSpan ReactionTime
    {
        get => _keys.ReactionTime;
        set => _keys.ReactionTime = value;
    }

    /// <summary>Gets the running actions of the dialogs.</summary>
    internal IReadOnlyList<WorkItem> Running
    {
        get
        {
            var items = new List<WorkItem>();
            foreach (var layer in _pending)
            {
                if (layer.Running is { } item)
                {
                    items.Add(item);
                }
            }

            return items;
        }
    }

    /// <summary>Gets the topmost dialog.</summary>
    private DialogLayer? Top => _layers.Count == 0 ? null : _layers[^1];

    /// <summary>Gets a value indicating whether a new dialog must not take the keyboard, because the user has continued with something else or has just got another question.</summary>
    private bool IsLate => _steps.IsLate || (Top is { } top && _steps.IsBefore(top.Opened));

    /// <summary>Creates a hidden host.</summary>
    /// <param name="steps">Keys and clicks of the user.</param>
    /// <returns>The host.</returns>
    internal static DialogHost Create(UserSteps steps)
    {
        var host = new DialogHost(steps) { IsVisible = false };
        host.AddHandler(GotFocusEvent, (_, e) => host.OnFocused(e.Source as InputElement), handledEventsToo: true);
        return host;
    }

    /// <summary>Hides the failure of the primary action in the topmost dialog, because the user continued with something else.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ClearFailure() => Top?.ClearFailure();

    /// <summary>Shows a dialog until it is dismissed or its action succeeds.</summary>
    /// <param name="title">Title.</param>
    /// <param name="body">Content.</param>
    /// <param name="action">Primary action name, or null for information.</param>
    /// <param name="submit">Primary action. Failures are shown in the dialog so that input can be corrected.</param>
    /// <returns>Whether the action succeeded.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<bool> ShowAsync(string title, Control body, string? action, Func<CancellationToken, Task>? submit) =>
        ShowAsync(title, body, action, submit is null ? null : (_, token) => submit(token), DialogOptions.Default);

    /// <summary>Shows a dialog whose action can report progress. When the user has continued with something else, it appears without the keyboard, so that no typed key answers it.</summary>
    /// <param name="title">Title.</param>
    /// <param name="body">Content.</param>
    /// <param name="action">Primary action name, or null for information.</param>
    /// <param name="submit">Primary action, started on the interface thread.</param>
    /// <param name="options">Appearance.</param>
    /// <returns>Whether the action succeeded.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<bool> ShowAsync(
        string title,
        Control body,
        string? action,
        Func<IProgress<WorkProgress>, CancellationToken, Task>? submit,
        DialogOptions options) => RunAsync(DialogLayer.Create(title, body, action, submit, options with { IsLate = options.IsLate || IsLate }));

    /// <summary>Asks a question.</summary>
    /// <param name="title">Question that names the target, such as "Drop customers?".</param>
    /// <param name="text">Consequence in plain words.</param>
    /// <param name="action">Verb on the button.</param>
    /// <param name="danger">Whether the action destroys something. The keyboard then starts on Cancel.</param>
    /// <param name="typeToConfirm">Text that must be typed before the button works, or null.</param>
    /// <param name="isLate">Whether the question follows work in the background, so that no key that is typed at this moment may answer it.</param>
    /// <returns>Whether the user agreed.</returns>
    internal async Task<bool> ConfirmAsync(string title, string text, string action, bool danger = false, string? typeToConfirm = null, bool isLate = false)
    {
        var message = Build.Text(text);
        if (typeToConfirm is null)
        {
            var options = new DialogOptions { IsDanger = danger, StartsOnClose = danger, IsLate = isLate };
            return await ShowAsync(title, message, action, static (_, _) => Task.CompletedTask, options);
        }

        using var ready = new StateSignal<bool>(false);
        var input = new TextBox();
        input.TextChanged += (_, _) => ready.Value = string.Equals(input.Text?.Trim(), typeToConfirm, StringComparison.Ordinal);
        var body = new StackPanel { Spacing = FieldGap };
        body.Children.AddRange([message, Build.Field($"Type {typeToConfirm} to confirm", input)]);
        return await ShowAsync(title, body, action, static (_, _) => Task.CompletedTask, new DialogOptions { IsDanger = danger, Ready = ready, IsLate = isLate });
    }

    /// <summary>Shows a message until it is closed.</summary>
    /// <param name="title">Title.</param>
    /// <param name="text">Message, which can be selected and copied.</param>
    /// <param name="isLate">Whether the message follows work in the background, so that no key that is typed at this moment may close it.</param>
    /// <returns>Completion when the message is closed.</returns>
    internal Task MessageAsync(string title, string text, bool isLate = false)
    {
        var message = Build.Paint(new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, TextBlock.ForegroundProperty, Palette.Text);
        return ShowAsync(title, message, null, null, new DialogOptions { StartsOnClose = true, IsLate = isLate });
    }

    /// <summary>Shows a panel near the top of the window until it is dismissed.</summary>
    /// <param name="panel">Content.</param>
    /// <param name="name">Accessible name.</param>
    /// <returns>Completion when the panel is closed. Call <see cref="Dismiss"/> to close it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task ShowPanelAsync(Control panel, string name) => RunAsync(DialogLayer.CreatePanel(panel, name, IsLate));

    /// <summary>Cancels the running action of the topmost dialog, or closes the dialog without applying it.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Dismiss() => Top?.Dismiss();

    /// <summary>Moves the keyboard to the closing button of the topmost dialog, when the control that had it is gone and no other one may take the next key.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void FocusClose() => Top?.FocusClose();

    /// <summary>Waits until no dialog is open, for work that would change the view behind it.</summary>
    /// <returns>Completion after the last dialog was closed.</returns>
    internal async Task WhenClosedAsync()
    {
        while (IsOpen)
        {
            _closing ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            await _closing.Task;
        }
    }

    /// <summary>Closes every dialog, which happens when the window closes.</summary>
    internal void CloseAll()
    {
        _isEnding = true;
        foreach (var layer in _layers)
        {
            layer.Finish(false);
        }
    }

    /// <summary>Takes the keyboard back from a view behind the dialog, which can ask for it when its rows arrive.</summary>
    internal void KeepKeyboard()
    {
        if (Top is { } top && (_latest is not { } latest || !top.IsVisualAncestorOf(latest) || !latest.Focus()))
        {
            top.FocusFirst();
        }
    }

    /// <summary>Returns a lost keyboard to the topmost dialog, so that keys never reach the view behind it.</summary>
    /// <param name="key">Pressed key.</param>
    /// <returns>Whether the key was used.</returns>
    internal bool Recover(Key key)
    {
        // An open list has its own window, so only the logical tree shows that it belongs to the dialog.
        if (Top is not { } top || (FocusFinder.Current(top) is { } focused && top.IsLogicalAncestorOf(focused)) || FocusFinder.IsWithin(top))
        {
            return false;
        }

        if (key is Key.Escape)
        {
            top.Dismiss();
        }
        else
        {
            top.FocusFirst();
        }

        return true;
    }

    /// <summary>Shows a layer above the others until it finishes.</summary>
    /// <param name="layer">Dialog.</param>
    /// <returns>The dialog result.</returns>
    private async Task<bool> RunAsync(DialogLayer layer)
    {
        layer.Previous = FocusPlace.Of(this);
        Top?.SetActive(false);
        layer.Report = Report;
        layer.Opened = _steps.Next();
        _pending.Add(layer);
        _layers.Add(layer);
        Children.Add(layer);
        ShowLayers();
        layer.SetActive(true);
        layer.FocusFirst();
        await layer.Closed;
        Remove(layer);

        // What an action has done is known only when it has ended, also when its dialog was closed before.
        var result = await layer.Completion;
        _ = _pending.Remove(layer);
        return result && !_isEnding;
    }

    /// <summary>Removes a closed dialog. When another one has opened above it, the user is already there, so the keyboard and the held key stay with that one.</summary>
    /// <param name="layer">Closed dialog.</param>
    private void Remove(DialogLayer layer)
    {
        var index = _layers.IndexOf(layer);
        if (index < _layers.Count - 1)
        {
            // The next dialog cannot return the keyboard to a control that disappears here.
            var next = _layers[index + 1];
            next.Previous = next.Previous?.IsWithin(layer) is true ? layer.Previous : next.Previous;
            _layers.RemoveAt(index);
            _ = Children.Remove(layer);
            return;
        }

        // The next press of an impatient user must neither change the page nor close a message that follows.
        if (layer.IsPressedAgain)
        {
            _keys.Renew();
        }
        else
        {
            _keys.IgnoreHeld();
        }

        // The answer is a step of the user. What follows it can take the keyboard again.
        _steps.Continue();
        _layers.RemoveAt(index);
        _ = Children.Remove(layer);
        ShowLayers();
        Top?.SetActive(true);
        Restore(layer.Previous);
    }

    /// <summary>Remembers the control with the keyboard, and takes the keyboard back from a dialog below the topmost one, which can ask for it when its action ends.</summary>
    /// <param name="control">Control that has received the keyboard, or null.</param>
    private void OnFocused(InputElement? control)
    {
        if (control is not null && _layers.FindIndex(layer => IsPart(layer, control)) is >= 0 and var index && index < _layers.Count - 1)
        {
            KeepKeyboard();
            return;
        }

        _latest = control;

        // An open list has its own window, so only the logical tree shows that it belongs to its dialog.
        static bool IsPart(DialogLayer layer, InputElement control) => ReferenceEquals(layer, control) || layer.IsVisualAncestorOf(control) || layer.IsLogicalAncestorOf(control);
    }

    /// <summary>Shows this control and blocks the content behind it while a dialog is open.</summary>
    private void ShowLayers()
    {
        IsVisible = IsOpen;
        Behind?.IsHitTestVisible = !IsOpen;
        if (IsOpen)
        {
            return;
        }

        _closing?.SetResult();
        _closing = null;
    }

    /// <summary>Returns the keyboard to where it was before a dialog.</summary>
    /// <param name="previous">Place that had the keyboard, or null.</param>
    private void Restore(FocusPlace? previous)
    {
        if (previous?.Return() is true)
        {
            return;
        }

        if (Top is { } top)
        {
            top.FocusFirst();
        }
        else
        {
            FocusFallback?.Invoke();
        }
    }
}

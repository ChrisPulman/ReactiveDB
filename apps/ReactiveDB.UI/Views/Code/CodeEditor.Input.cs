// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Pointer, keyboard and clipboard input.</summary>
internal sealed partial class CodeEditor
{
    /// <summary>Lines moved by one wheel step.</summary>
    private const double WheelLines = 3;

    /// <summary>Clicks that select a line.</summary>
    private const int LineClicks = 3;

    /// <summary>Time between two steps while a selection scrolls the text.</summary>
    private static readonly TimeSpan ScrollTime = TimeSpan.FromMilliseconds(40);

    /// <summary>Text selected by the first click of a drag, which stays selected.</summary>
    private CodeRange? _pressed;

    /// <summary>Clicks of the present drag.</summary>
    private int _clicks;

    /// <summary>Scrolls while the pointer is held outside of the text.</summary>
    private DispatcherTimer? _scrolling;

    /// <summary>Open context menu.</summary>
    private ContextMenu? _menu;

    /// <summary>Copies the selection, or the line of the caret when nothing is selected.</summary>
    /// <returns>Completion of the copy.</returns>
    internal async Task CopyAsync()
    {
        var text = Buffer.Selection.IsEmpty ? $"{Buffer.Text[Buffer.Caret.Line]}{CodeText.Break}" : Buffer.Selected;
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    /// <summary>Moves the selection, or the line of the caret, to the clipboard.</summary>
    /// <returns>Completion of the copy.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task CutAsync() => CutAsync(CopyAsync());

    /// <summary>Removes the selection, or the line of the caret, at once, because the user can type before the clipboard has answered.</summary>
    /// <param name="copying">Copy of the text, which stays when the copy has failed already.</param>
    /// <returns>Completion of the copy.</returns>
    internal Task CutAsync(Task copying)
    {
        if (copying.IsFaulted)
        {
            return copying;
        }

        if (Buffer.Selection.IsEmpty)
        {
            CodeCommands.DeleteLines(Buffer);
        }
        else
        {
            Buffer.Insert(string.Empty);
        }

        Reveal();
        return copying;
    }

    /// <summary>Replaces the selection with the text of the clipboard.</summary>
    /// <returns>Completion of the change.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task PasteAsync() => TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? PasteAsync(clipboard.TryGetTextAsync()) : Task.CompletedTask;

    /// <summary>Replaces the present selection as soon as the clipboard has answered. Text that was typed in the meantime stays, and the new text follows it.</summary>
    /// <param name="reading">Text of the clipboard.</param>
    /// <returns>Completion of the change.</returns>
    internal async Task PasteAsync(Task<string?> reading)
    {
        var (selection, version) = (Buffer.Selection, Buffer.Text.Version);
        if (await reading is not { Length: > 0 } text)
        {
            return;
        }

        Buffer.Selection = Buffer.Text.Version == version ? selection : new(Buffer.Caret);
        Buffer.Insert(text);
        Reveal();
    }

    /// <summary>Selects the whole text.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void SelectAll() => Buffer.Selection = new(default, Buffer.Text.End);

    /// <summary>Selects a line with its ending.</summary>
    /// <param name="line">Zero-based line.</param>
    /// <returns>The line.</returns>
    internal CodeRange LineAt(int line) => new(new CodePosition(line, 0), line + 1 < Buffer.Text.Count ? new(line + 1, 0) : Buffer.Text.End);

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && (KeyFilter?.Invoke(e) is true || CodeKeyboard.Handle(this, e)))
        {
            e.Handled = true;
        }
    }

    /// <inheritdoc/>
    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]))
        {
            return;
        }

        e.Handled = true;
        Buffer.Type(e.Text);
        Reveal();
        Typed.OnNext(e.Text);
    }

    /// <inheritdoc/>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        e.Handled = true;
        if (Gestures.IsCommand(e.KeyModifiers))
        {
            Zoomed.OnNext(Math.Sign(e.Delta.Y));
            return;
        }

        var step = (e.KeyModifiers & KeyModifiers.Shift) != 0 && e.Delta.X == 0 ? new(e.Delta.Y, 0) : e.Delta;
        Offset -= step * (Font.LineHeight * WheelLines);
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _ = Focus();
        if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        e.Handled = true;
        var point = e.GetPosition(this);
        _clicks = point.X < Gutter ? LineClicks : ((e.ClickCount - 1) % LineClicks) + 1;
        var range = RangeAt(PositionAt(point));
        if ((e.KeyModifiers & KeyModifiers.Shift) != 0 && _clicks == 1)
        {
            range = new(Buffer.Selection.Anchor, range.Caret);
        }

        _pressed = _clicks == 1 ? new(range.Anchor) : range;
        Select(range);
        e.Pointer.Capture(this);
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        Cursor = point.X < Gutter ? Cursor.Default : new(StandardCursorType.Ibeam);
        if (_pressed is null)
        {
            return;
        }

        Extend(point);
        StopScrolling();
        if (point.Y >= 0 && point.Y <= Bounds.Height)
        {
            return;
        }

        _scrolling = new(ScrollTime, DispatcherPriority.Input, (_, _) => Extend(point));
        _scrolling.Start();
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        StopSelecting();
        e.Pointer.Capture(null);
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        StopSelecting();
    }

    /// <summary>Selects from the pressed text to a point.</summary>
    /// <param name="point">Position of the pointer.</param>
    private void Extend(Point point)
    {
        if (_pressed is not { } pressed)
        {
            StopScrolling();
            return;
        }

        var range = RangeAt(PositionAt(point));
        Select(range.Start < pressed.Start ? new(pressed.End, range.Start) : new(pressed.Start, range.End));
    }

    /// <summary>Gets the text that a click selects.</summary>
    /// <param name="position">Place of the click.</param>
    /// <returns>The place, its word or its line.</returns>
    private CodeRange RangeAt(CodePosition position)
    {
        if (_clicks == LineClicks)
        {
            return LineAt(position.Line);
        }

        return _clicks == 1 ? new(position) : CodeMotion.WordAt(Buffer.Text, position);
    }

    /// <summary>Ends a drag.</summary>
    private void StopSelecting()
    {
        _pressed = null;
        StopScrolling();
    }

    /// <summary>Ends scrolling by the pointer.</summary>
    private void StopScrolling()
    {
        _scrolling?.Stop();
        _scrolling = null;
    }

    /// <summary>Opens the context menu at the pointer or the caret.</summary>
    /// <param name="sender">Control.</param>
    /// <param name="e">Request details.</param>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        if (e.TryGetPosition(this, out var point) && PositionAt(point) is var position && (position < Buffer.Selection.Start || position > Buffer.Selection.End))
        {
            Move(position, false);
        }

        _menu?.Close();
        _menu = new() { ItemsSource = Menu?.Invoke() ?? [] };
        _menu.Open(this);
    }

    /// <summary>Tells screen readers about a changed text.</summary>
    private void Report()
    {
        if (ControlAutomationPeer.FromElement(this) is CodeEditorPeer peer)
        {
            peer.Report();
        }
    }
}

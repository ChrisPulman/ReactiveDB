// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.State.Code;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Finds and replaces text in an editor and goes to a line.</summary>
internal sealed class CodeFindBar : UserControl, IDisposable
{
    /// <summary>Width of the text inputs.</summary>
    private const double TextWidth = 210;

    /// <summary>Width of the line input.</summary>
    private const double LineWidth = 90;

    /// <summary>Time without a change of the text before it is searched again.</summary>
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(200);

    /// <summary>Space around the inputs.</summary>
    private static readonly Thickness BarMargin = new(8, 5);

    /// <summary>Editor to search.</summary>
    private readonly CodeEditor _editor;

    /// <summary>Text to find.</summary>
    private readonly TextBox _text = Input("Find", "Find text", TextWidth);

    /// <summary>New text.</summary>
    private readonly TextBox _replacement = Input("Replace with", "Replace with", TextWidth);

    /// <summary>Line to show.</summary>
    private readonly TextBox _line = Input("Line", "Go to line", LineWidth);

    /// <summary>Whether capital letters differ from small ones.</summary>
    private readonly ToggleButton _case = Option("Aa", "Match case");

    /// <summary>Whether only whole words are found.</summary>
    private readonly ToggleButton _words = Option("W", "Match whole words");

    /// <summary>Whether the text is a regular expression.</summary>
    private readonly ToggleButton _expression = Option(".*", "Use a regular expression");

    /// <summary>Outcome of the search.</summary>
    private readonly TextBlock _status = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Inputs that find text.</summary>
    private readonly WrapPanel _finding = Row();

    /// <summary>Inputs that replace text.</summary>
    private readonly WrapPanel _replacing = Row();

    /// <summary>Inputs that go to a line.</summary>
    private readonly WrapPanel _going = Row();

    /// <summary>Subscriptions to the text.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Version of the text that was searched, or -1.</summary>
    private int _version = -1;

    /// <summary>What was searched last, or null.</summary>
    private CodeSearch? _searched;

    /// <summary>Stops the present search.</summary>
    private CancellationTokenSource? _searching;

    /// <summary>Present or latest search with what it looks for, so that keys that are pressed during it share it.</summary>
    private (CodeSearch? Search, int Version, Task<bool> Found) _latest = (null, -1, Task.FromResult(false));

    /// <summary>Initializes a new instance of the <see cref="CodeFindBar"/> class.</summary>
    /// <param name="editor">Editor to search.</param>
    private CodeFindBar(CodeEditor editor)
    {
        _editor = editor;
        IsVisible = false;
    }

    /// <summary>Gets what the inputs describe, or null without text.</summary>
    private CodeSearch? Search =>
        string.IsNullOrEmpty(_text.Text) ? null : new(_text.Text, _case.IsChecked is true, _words.IsChecked is true, _expression.IsChecked is true);

    /// <inheritdoc/>
    public void Dispose()
    {
        _subscriptions.Dispose();
        Stop();
    }

    /// <summary>Creates a hidden bar.</summary>
    /// <param name="editor">Editor to search.</param>
    /// <returns>The bar.</returns>
    internal static CodeFindBar Create(CodeEditor editor)
    {
        var bar = new CodeFindBar(editor);
        AutomationProperties.SetLiveSetting(bar._status, AutomationLiveSetting.Polite);
        ToolTip.SetTip(bar._text, "Enter finds the next place, Shift+Enter the previous one");
        ToolTip.SetTip(bar._line, "Enter goes to the line");
        bar._finding.Children.AddRange(
        [
            bar._text,
            bar._case,
            bar._words,
            bar._expression,
            Build.Action("Previous", "Find the previous place (Shift+F3)", () => bar.FindAsync(false).Watch()),
            Build.Action("Next", "Find the next place (F3)", () => bar.FindAsync(true).Watch()),
            Build.IconAction(Icons.Close, "Close find bar", bar.Close),
            bar._status,
        ]);
        bar._replacing.Children.AddRange(
        [
            bar._replacement,
            Build.Action("Replace", "Replace the selected place and find the next one", () => bar.ReplaceOneAsync().Watch()),
            Build.Action("Replace all", "Replace every place", () => bar.ReplaceAllAsync().Watch()),
        ]);
        bar._going.Children.AddRange([bar._line, Build.Action("Go", "Go to the line", bar.GoTo), Build.IconAction(Icons.Close, "Close line input", bar.Close)]);
        var layout = new StackPanel { Margin = BarMargin, Spacing = Build.Gap };
        layout.Children.AddRange([bar._finding, bar._replacing, bar._going]);

        // The new text is entered right after the old one, before the options.
        (bar._text.TabIndex, bar._replacement.TabIndex) = (0, 1);
        KeyboardNavigation.SetTabNavigation(layout, KeyboardNavigationMode.Local);
        bar.Content = Build.Paint(new Border { Child = layout }, Border.BackgroundProperty, Palette.Header);
        bar._text.TextChanged += (_, _) => bar.Refresh(true);
        foreach (var option in (ToggleButton[])[bar._case, bar._words, bar._expression])
        {
            option.IsCheckedChanged += (_, _) => bar.Refresh(true);
        }

        _ = editor.Buffer.Changed.Throttle(SearchDelay).ObserveOn(AvaloniaScheduler.For(Dispatcher.UIThread)).Subscribe(_ => bar.Refresh(false)).DisposeWith(bar._subscriptions);
        return bar;
    }

    /// <summary>Shows the inputs that find text.</summary>
    /// <param name="replace">Whether to show the inputs that replace it as well.</param>
    internal void OpenText(bool replace)
    {
        _finding.IsVisible = true;
        _replacing.IsVisible = replace;
        _going.IsVisible = false;
        var selection = _editor.Buffer.Selection;
        if (!selection.IsEmpty && selection.Start.Line == selection.End.Line)
        {
            _text.Text = _editor.Buffer.Selected;
        }

        Open(_text);
        Refresh(false);
    }

    /// <summary>Shows the input for a line number.</summary>
    internal void OpenLine()
    {
        _finding.IsVisible = false;
        _replacing.IsVisible = false;
        _going.IsVisible = true;
        _line.Text = (_editor.Buffer.Caret.Line + 1).ToString(CultureInfo.CurrentCulture);
        Open(_line);
    }

    /// <summary>Selects the next or previous place, or asks for a text.</summary>
    /// <param name="forward">Whether to search towards the end. Both directions continue at the other end.</param>
    /// <returns>Completion of the search.</returns>
    internal async Task FindAsync(bool forward)
    {
        if (Search is null)
        {
            OpenText(false);
            return;
        }

        if (await UpdateAsync())
        {
            Select(forward, forward ? _editor.Buffer.Selection.End : _editor.Buffer.Selection.Start);
        }
    }

    /// <summary>Hides the bar and returns to the editor.</summary>
    internal void Close()
    {
        Stop();
        _editor.Matches = [];
        _status.Text = string.Empty;
        _version = -1;
        IsVisible = false;
        _ = _editor.Focus();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var isText = _text.IsFocused || _replacement.IsFocused || _line.IsFocused;
        if (e.Handled || !(e.Key is Key.Escape || (e.Key is Key.Enter && isText)))
        {
            return;
        }

        e.Handled = true;
        if (e.Key is Key.Escape)
        {
            Close();
        }
        else if (_line.IsFocused)
        {
            GoTo();
        }
        else if (_replacement.IsFocused)
        {
            ReplaceOneAsync().Watch();
        }
        else
        {
            FindAsync((e.KeyModifiers & KeyModifiers.Shift) == 0).Watch();
        }
    }

    /// <summary>Creates a text input.</summary>
    /// <param name="hint">Text shown while it is empty.</param>
    /// <param name="name">Accessible name.</param>
    /// <param name="width">Width.</param>
    /// <returns>The input.</returns>
    private static TextBox Input(string hint, string name, double width)
    {
        var box = new TextBox { Width = width, PlaceholderText = hint };
        AutomationProperties.SetName(box, name);
        return box;
    }

    /// <summary>Creates a switch.</summary>
    /// <param name="text">Short label.</param>
    /// <param name="name">Accessible name and hint.</param>
    /// <returns>The switch.</returns>
    private static ToggleButton Option(string text, string name)
    {
        var button = new ToggleButton { Content = text };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        return button;
    }

    /// <summary>Creates a row of inputs that wraps in a narrow window.</summary>
    /// <returns>The panel.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static WrapPanel Row() => new() { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>Shows the bar.</summary>
    /// <param name="input">Input that receives the keyboard.</param>
    private void Open(TextBox input)
    {
        IsVisible = true;

        // An input that was never visible has no place in the window yet and would refuse the keyboard.
        UpdateLayout();
        _ = input.Focus();
        input.SelectAll();
    }

    /// <summary>Searches again after a change.</summary>
    /// <param name="select">Whether to select the first place from the caret on.</param>
    private void Refresh(bool select)
    {
        if (IsVisible && _finding.IsVisible)
        {
            RefreshAsync(select).Watch();
        }
    }

    /// <summary>Searches again after a change.</summary>
    /// <param name="select">Whether to select the first place from the caret on.</param>
    /// <returns>Completion of the search.</returns>
    private async Task RefreshAsync(bool select)
    {
        if (await UpdateAsync() && select)
        {
            Select(true, _editor.Buffer.Selection.Start);
        }
    }

    /// <summary>Finds every place, unless the last search is still right or the present one is for the same places.</summary>
    /// <returns>Whether the places are known.</returns>
    private Task<bool> UpdateAsync()
    {
        var (search, version) = (Search, _editor.Buffer.Text.Version);
        if (search is null)
        {
            Stop();
            Forget(string.Empty);
            return Task.FromResult(false);
        }

        if (search == _searched && version == _version)
        {
            return Task.FromResult(true);
        }

        if (_searching is null || (search, version) != (_latest.Search, _latest.Version))
        {
            Stop();
            _searching = new();
            _latest = (search, version, SearchAsync(search, version, _searching.Token));
        }

        return _latest.Found;
    }

    /// <summary>Finds every place on a worker thread.</summary>
    /// <param name="search">What is searched.</param>
    /// <param name="version">Version of the text.</param>
    /// <param name="token">Stops the search.</param>
    /// <returns>Whether the places are known.</returns>
    private async Task<bool> SearchAsync(CodeSearch search, int version, CancellationToken token)
    {
        try
        {
            var text = _editor.Buffer.Text.ToString();
            var found = await Task.Run(() => search.Find(text, token), token);
            if (version != _editor.Buffer.Text.Version || token.IsCancellationRequested)
            {
                return false;
            }

            _editor.Matches = found.ConvertAll(match => new CodeRange(_editor.Buffer.Text.Position(match.Start), _editor.Buffer.Text.Position(match.Start + match.Length)));
            (_searched, _version) = (search, version);
            Describe();
            return true;
        }
        catch (OperationCanceledException)
        {
            // Another search replaced this one and shows its own outcome.
            return false;
        }
        catch (FormatException error)
        {
            Forget(error.Message);
            return false;
        }
    }

    /// <summary>Removes the found places.</summary>
    /// <param name="reason">Reason that is shown.</param>
    private void Forget(string reason)
    {
        _editor.Matches = [];
        _searched = null;
        _status.Text = reason;
    }

    /// <summary>Selects a found place.</summary>
    /// <param name="forward">Whether to search towards the end.</param>
    /// <param name="from">Place where the search starts.</param>
    private void Select(bool forward, CodePosition from)
    {
        var matches = _editor.Matches;
        if (matches.Count == 0)
        {
            return;
        }

        var index = 0;
        while (index < matches.Count && (forward ? matches[index].Start < from : matches[index].End <= from))
        {
            index++;
        }

        index = forward ? index % matches.Count : (index + matches.Count - 1) % matches.Count;
        _editor.Select(matches[index]);
        Describe();
    }

    /// <summary>Shows the number of places and the selected one.</summary>
    private void Describe()
    {
        var count = _editor.Matches.Count;
        var selected = SelectedMatch();
        var total = count == CodeSearch.MaximumMatches ? $"{count:N0} or more" : $"{count:N0}";
        var found = selected >= 0 ? $"{selected + 1:N0} of {total}" : $"{total} found";
        _status.Text = count == 0 ? "Not found" : found;
    }

    /// <summary>Finds the place that is selected in the editor.</summary>
    /// <returns>Its index, or -1.</returns>
    private int SelectedMatch()
    {
        var (start, end) = (_editor.Buffer.Selection.Start, _editor.Buffer.Selection.End);
        for (var index = 0; index < _editor.Matches.Count; index++)
        {
            if (_editor.Matches[index].Start == start && _editor.Matches[index].End == end)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Replaces the selected place and selects the next one.</summary>
    /// <returns>Completion of the search.</returns>
    private async Task ReplaceOneAsync()
    {
        if (Search is not { } search || !await UpdateAsync())
        {
            return;
        }

        if (SelectedMatch() >= 0)
        {
            var text = _editor.Buffer.Text;
            var start = text.Offset(_editor.Buffer.Selection.Start);
            _editor.Buffer.Insert(search.Expand(text.ToString(), start, _replacement.Text ?? string.Empty));
        }

        await FindAsync(true);
    }

    /// <summary>Replaces every place, or shows why the text to find cannot be used.</summary>
    /// <returns>Completion of the change.</returns>
    private async Task ReplaceAllAsync()
    {
        if (Search is not { } search)
        {
            return;
        }

        try
        {
            await ReplaceAllAsync(search, _replacement.Text ?? string.Empty);
        }
        catch (FormatException error)
        {
            Forget(error.Message);
        }
    }

    /// <summary>Replaces every place as one step. Text that is typed during the work is part of it.</summary>
    /// <param name="search">What is replaced.</param>
    /// <param name="replacement">New text.</param>
    /// <returns>Completion of the change.</returns>
    private async Task ReplaceAllAsync(CodeSearch search, string replacement)
    {
        var buffer = _editor.Buffer;
        int version;
        int count;
        string changed;
        do
        {
            version = buffer.Text.Version;
            var text = buffer.Text.ToString();
            (changed, count) = await Task.Run(() => search.ReplaceAll(text, replacement, CancellationToken.None));
        }
        while (version != buffer.Text.Version);

        if (count == 0)
        {
            _ = await UpdateAsync();
            return;
        }

        var caret = buffer.Caret;
        buffer.Change(() =>
        {
            buffer.Replace(default, buffer.Text.End, changed);
            return new(buffer.Text.Limit(caret));
        });
        _ = await UpdateAsync();
        _status.Text = $"Replaced {count:N0}";
    }

    /// <summary>Moves to the entered line.</summary>
    private void GoTo()
    {
        const NumberStyles styles = NumberStyles.AllowThousands | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        if (!int.TryParse(_line.Text, styles, CultureInfo.CurrentCulture, out var line))
        {
            _line.SelectAll();
            return;
        }

        _editor.Move(_editor.Buffer.Text.Limit(new(line - 1, 0)), false);
        Close();
    }

    /// <summary>Stops the present search.</summary>
    private void Stop()
    {
        _searching?.Cancel();
        _searching?.Dispose();
        _searching = null;
    }
}

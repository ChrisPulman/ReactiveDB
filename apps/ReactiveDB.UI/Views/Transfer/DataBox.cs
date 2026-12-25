// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using ReactiveDB.UI.State.Transfer;

namespace ReactiveDB.UI.Views.Transfer;

/// <summary>Selects data: files, a folder, or text from the clipboard.</summary>
internal sealed class DataBox : UserControl, IDisposable
{
    /// <summary>Largest height of the pasted text.</summary>
    private const double TextHeight = 110;

    /// <summary>Character between several paths.</summary>
    private const char PathSign = ';';

    /// <summary>Hint in the empty field of the paths.</summary>
    private const string PathHint = "Path of a file or folder";

    /// <summary>Milliseconds without another key before the input is read.</summary>
    private const int TypingPause = 250;

    /// <summary>System dialogs.</summary>
    private readonly Files _files;

    /// <summary>Reports changes.</summary>
    private readonly Action _changed;

    /// <summary>Paths of the files or the folder.</summary>
    private readonly TextBox _paths = new() { PlaceholderText = PathHint };

    /// <summary>Pasted text.</summary>
    private readonly TextBox _text = new() { AcceptsReturn = true, MaxHeight = TextHeight, FontFamily = Build.Monospace, TextWrapping = TextWrapping.NoWrap, IsVisible = false };

    /// <summary>File with the pasted text.</summary>
    private readonly PastedText _pasted = new();

    /// <summary>Initializes a new instance of the <see cref="DataBox"/> class.</summary>
    /// <param name="files">System dialogs.</param>
    /// <param name="changed">Reports changes.</param>
    private DataBox(Files files, Action changed)
    {
        _files = files;
        _changed = changed;
    }

    /// <summary>Gets a number that is another one as soon as other data is chosen. It stays the same while the user corrects the pasted text.</summary>
    internal int Choice { get; private set; }

    /// <summary>Gets a value indicating whether nothing is selected.</summary>
    internal bool IsEmpty => string.IsNullOrWhiteSpace(_text.IsVisible ? _text.Text : _paths.Text);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _pasted.Dispose();

    /// <summary>Creates the box.</summary>
    /// <param name="files">System dialogs.</param>
    /// <param name="paths">First paths.</param>
    /// <param name="changed">Reports changes.</param>
    /// <returns>The box.</returns>
    internal static DataBox Create(Files files, IReadOnlyList<string> paths, Action changed)
    {
        var view = new DataBox(files, changed);
        view._paths.Text = string.Join(PathSign, paths);
        view._paths.TextChanged += (_, _) => view.ChangePaths();
        view._text.TextChanged += (_, _) => changed();
        AutomationProperties.SetName(view._paths, "File or folder");
        AutomationProperties.SetName(view._text, "Pasted text");
        var buttons = Build.Row(
            Build.Action("Files…", "Choose one or more data files", () => _ = view.ChooseFilesAsync()),
            Build.Action("Folder…", "Choose a folder of data files, or a Delta Lake or Iceberg table", () => _ = view.ChooseFolderAsync()),
            Build.Action("Paste", "Use the text of the clipboard", () => view.PasteAsync().Watch()));
        var line = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = Build.Gap };
        line.Children.AddRange([view._paths, Build.Placed(buttons, 0, 1)]);
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange([line, view._text]);
        view.Content = layout;
        return view;
    }

    /// <summary>Moves the keyboard to the path.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Start() => _ = _paths.Focus();

    /// <summary>Creates a function that finds the selected files on a worker thread.</summary>
    /// <returns>Function that returns paths.</returns>
    internal Func<CancellationToken, Task<IReadOnlyList<string>>> Resolve()
    {
        var isText = _text.IsVisible;
        var text = (isText ? _text.Text : _paths.Text?.Trim().Trim('"')) ?? string.Empty;
        return async token =>
        {
            // A half typed path often names a folder with many files.
            await Task.Delay(TypingPause, token).ConfigureAwait(false);
            if (isText)
            {
                return [await _pasted.WriteAsync(text, token).ConfigureAwait(false)];
            }

            return Path.Exists(text) ? [text] : text.Split(PathSign, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        };
    }

    /// <summary>Chooses files.</summary>
    /// <returns>Completion of the choice.</returns>
    private async Task ChooseFilesAsync()
    {
        if (await _files.OpenSeveralAsync("Import data files") is { Count: > 0 } paths)
        {
            Use(string.Join(PathSign, paths));
        }
    }

    /// <summary>Chooses a folder.</summary>
    /// <returns>Completion of the choice.</returns>
    private async Task ChooseFolderAsync()
    {
        if (await _files.OpenFolderAsync("Import a folder") is { } path)
        {
            Use(path);
        }
    }

    /// <summary>Shows the text of the clipboard, or an empty field to type in.</summary>
    /// <returns>Completion of the action.</returns>
    private async Task PasteAsync()
    {
        var text = TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;
        _text.IsVisible = true;
        _paths.Text = string.Empty;
        _text.Text = text ?? string.Empty;
        _ = _text.Focus();
        ChangePaths();
    }

    /// <summary>Uses a typed path instead of pasted text.</summary>
    private void ChangePaths()
    {
        Choice++;
        _text.IsVisible &= string.IsNullOrEmpty(_paths.Text);
        _paths.PlaceholderText = _text.IsVisible ? "Text below" : PathHint;
        _changed();
    }

    /// <summary>Uses paths instead of pasted text.</summary>
    /// <param name="paths">Paths.</param>
    private void Use(string paths)
    {
        Choice++;
        _text.IsVisible = false;
        _paths.Text = paths;
        _changed();
    }
}

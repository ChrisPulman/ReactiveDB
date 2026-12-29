// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Views.Code;

namespace ReactiveDB.UI.Tests.Views.Code;

/// <summary>A window that contains only a SQL editor.</summary>
internal sealed class CodeWindow : IDisposable
{
    /// <summary>Window width.</summary>
    private const double WindowWidth = 800;

    /// <summary>Window height.</summary>
    private const double WindowHeight = 500;

    /// <summary>Share of a line above its middle.</summary>
    private const double Middle = 0.5;

    /// <summary>Temporary preferences.</summary>
    private readonly SettingsStore _settings = new(null);

    /// <summary>Window that shows the editor.</summary>
    private readonly Window _window;

    /// <summary>Initializes a new instance of the <see cref="CodeWindow"/> class.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="text">Text of the editor.</param>
    private CodeWindow(CodeSyntax syntax, string text)
    {
        Panel = CodePanel.Create(syntax, _settings);
        Editor.Buffer.Load(text);
        _window = new() { Width = WindowWidth, Height = WindowHeight, Content = Panel };
        _window.Show();
        Interface.Focus(Editor);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Gets the panel with the editor and its find bar.</summary>
    internal CodePanel Panel { get; }

    /// <summary>Gets the editor.</summary>
    internal CodeEditor Editor => Panel.Editor;

    /// <summary>Gets the preferences.</summary>
    internal Settings Settings => _settings.State.Value;

    /// <summary>Gets the text.</summary>
    internal string Text => Editor.Buffer.Text.ToString();

    /// <summary>Gets the offset of the caret.</summary>
    internal int Caret => Editor.Buffer.Text.Offset(Editor.Buffer.Caret);

    /// <inheritdoc/>
    public void Dispose()
    {
        Panel.Dispose();
        _window.Close();
        _settings.Dispose();
    }

    /// <summary>Runs a check on the interface thread.</summary>
    /// <param name="syntax">Language.</param>
    /// <param name="text">Text of the editor. A vertical bar marks the caret.</param>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task RunAsync(CodeSyntax syntax, string text, Func<CodeWindow, Task> check) => Interface.RunAsync(async (_, _) =>
    {
        var caret = text.IndexOf('|', StringComparison.Ordinal);
        using var window = new CodeWindow(syntax, caret < 0 ? text : text.Remove(caret, 1));
        if (caret >= 0)
        {
            window.Editor.Buffer.Selection = new(window.Editor.Buffer.Text.Position(caret));
        }

        await check(window);
    });

    /// <summary>Presses a key several times.</summary>
    /// <param name="key">Key.</param>
    /// <param name="modifiers">Modifiers.</param>
    /// <param name="count">Number of presses.</param>
    internal void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None, int count = 1)
    {
        for (var press = 0; press < count; press++)
        {
            Interface.Press(Panel, key, modifiers);
        }
    }

    /// <summary>Types text with a key press for each letter.</summary>
    /// <param name="text">Text.</param>
    internal void Type(string text)
    {
        foreach (var letter in text)
        {
            Interface.Type(Panel, letter.ToString());
        }
    }

    /// <summary>Returns the place of a character in the window.</summary>
    /// <param name="offset">Offset in the text.</param>
    /// <returns>The center of the left edge.</returns>
    internal Point Place(int offset)
    {
        var position = Editor.Buffer.Text.Position(offset);
        return Editor.TranslatePoint(new(Editor.X(position) + 1, Editor.Top(position.Line) + (Editor.Font.LineHeight * Middle)), _window)!.Value;
    }

    /// <summary>Drags the mouse between two characters.</summary>
    /// <param name="from">First offset.</param>
    /// <param name="to">Last offset.</param>
    internal void Drag(int from, int to)
    {
        _window.MouseDown(Place(from), MouseButton.Left);
        _window.MouseMove(Place(to), RawInputModifiers.LeftMouseButton);
        _window.MouseUp(Place(to), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Clicks on a character.</summary>
    /// <param name="offset">Offset.</param>
    /// <param name="count">Number of clicks.</param>
    internal void Click(int offset, int count)
    {
        for (var click = 0; click < count; click++)
        {
            _window.MouseDown(Place(offset), MouseButton.Left);
            _window.MouseUp(Place(offset), MouseButton.Left);
        }

        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Turns the mouse wheel over the editor.</summary>
    /// <param name="lines">Direction and distance.</param>
    /// <param name="modifiers">Modifiers.</param>
    internal void Turn(double lines, RawInputModifiers modifiers)
    {
        _window.MouseWheel(Place(0), new(0, lines), modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Draws the window.</summary>
    /// <returns>The picture.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Avalonia.Media.Imaging.WriteableBitmap? Draw() => _window.CaptureRenderedFrame();
}

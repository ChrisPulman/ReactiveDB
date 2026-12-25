// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Keys of the editor.</summary>
internal static class CodeKeyboard
{
    /// <summary>Control or Command together with Shift.</summary>
    private const KeyModifiers CommandShift = KeyModifiers.Control | KeyModifiers.Shift;

    /// <summary>Alt together with Shift.</summary>
    private const KeyModifiers AltShift = KeyModifiers.Alt | KeyModifiers.Shift;

    /// <summary>Editing commands with their keys.</summary>
    private static readonly (KeyGesture Gesture, Action<CodeEditor> Run)[] Commands =
    [
        (new(Key.OemQuestion, KeyModifiers.Control), static editor => CodeCommands.ToggleComment(editor.Buffer)),
        (new(Key.Divide, KeyModifiers.Control), static editor => CodeCommands.ToggleComment(editor.Buffer)),
        (new(Key.D, KeyModifiers.Control), static editor => CodeCommands.Duplicate(editor.Buffer)),
        (new(Key.Down, AltShift), static editor => CodeCommands.DuplicateLines(editor.Buffer, true)),
        (new(Key.Up, AltShift), static editor => CodeCommands.DuplicateLines(editor.Buffer, false)),
        (new(Key.Down, KeyModifiers.Alt), static editor => CodeCommands.MoveLines(editor.Buffer, true)),
        (new(Key.Up, KeyModifiers.Alt), static editor => CodeCommands.MoveLines(editor.Buffer, false)),
        (new(Key.K, CommandShift), static editor => CodeCommands.DeleteLines(editor.Buffer)),
        (new(Key.L, KeyModifiers.Control), static editor => editor.Select(editor.LineAt(editor.Buffer.Caret.Line))),
        (new(Key.OemCloseBrackets, KeyModifiers.Control), JumpToBracket),
        (new(Key.Tab), static editor => CodeCommands.Indent(editor.Buffer)),
        (new(Key.Tab, KeyModifiers.Shift), static editor => CodeCommands.Outdent(editor.Buffer)),
        (new(Key.Enter), static editor => CodeCommands.Break(editor.Buffer)),
        (new(Key.Enter, KeyModifiers.Shift), static editor => CodeCommands.Break(editor.Buffer)),
    ];

    /// <summary>Handles a pressed key.</summary>
    /// <param name="editor">Editor.</param>
    /// <param name="e">Key details.</param>
    /// <returns>Whether the editor used it.</returns>
    internal static bool Handle(CodeEditor editor, KeyEventArgs e)
    {
        var isSlash = Gestures.IsCommand(e.KeyModifiers) && e.KeySymbol is "/";
        var index = isSlash ? 0 : Array.FindIndex(Commands, command => Gestures.Matches(command.Gesture, e.Key, e.KeyModifiers));
        if (index >= 0)
        {
            Commands[index].Run(editor);
            editor.Reveal();
            return true;
        }

        return HandlePlatform(editor, e) || HandleMotion(editor, e) || HandleDelete(editor, e);
    }

    /// <summary>Handles the shortcuts that depend on the operating system.</summary>
    /// <param name="editor">Editor.</param>
    /// <param name="e">Key details.</param>
    /// <returns>Whether the key is one of them.</returns>
    private static bool HandlePlatform(CodeEditor editor, KeyEventArgs e)
    {
        var keys = Hotkeys();
        (List<KeyGesture> Gestures, Action Run)[] commands =
        [
            (keys.Copy, () => editor.CopyAsync().Watch()),
            (keys.Cut, () => editor.CutAsync().Watch()),
            (keys.Paste, () => editor.PasteAsync().Watch()),
            (keys.Undo, () => _ = editor.Buffer.Undo()),
            (keys.Redo, () => _ = editor.Buffer.Redo()),
            (keys.SelectAll, editor.SelectAll),
        ];
        foreach (var (gestures, run) in commands)
        {
            if (!gestures.Exists(gesture => gesture.Matches(e)))
            {
                continue;
            }

            run();
            if (!ReferenceEquals(gestures, keys.SelectAll) && !ReferenceEquals(gestures, keys.Copy))
            {
                editor.Reveal();
            }

            return true;
        }

        return false;
    }

    /// <summary>Handles keys that move the caret or scroll.</summary>
    /// <param name="editor">Editor.</param>
    /// <param name="e">Key details.</param>
    /// <returns>Whether the key is one of them.</returns>
    private static bool HandleMotion(CodeEditor editor, KeyEventArgs e)
    {
        var extend = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        var isCommand = Gestures.IsCommand(e.KeyModifiers);
        var page = Math.Max(1, (int)(editor.Viewport.Height / editor.Font.LineHeight) - 1);
        var (key, isWord) = Translate(e);
        var lines = key switch
        {
            Key.Up => -1,
            Key.Down => 1,
            Key.PageUp => -page,
            Key.PageDown => page,
            _ => 0,
        };
        if (lines != 0)
        {
            if (!isCommand)
            {
                editor.MoveLines(lines, extend);
                return true;
            }

            if (key is Key.PageUp or Key.PageDown)
            {
                return false;
            }

            editor.Offset += new Avalonia.Vector(0, lines * editor.Font.LineHeight);
            return true;
        }

        if (Target(editor, key, isWord, isCommand, extend) is not { } position)
        {
            return false;
        }

        editor.Move(position, extend);
        return true;
    }

    /// <summary>Finds the place that a key moves to.</summary>
    /// <param name="editor">Editor.</param>
    /// <param name="key">Key.</param>
    /// <param name="isWord">Whether to move by words.</param>
    /// <param name="isCommand">Whether to move to the ends of the text.</param>
    /// <param name="extend">Whether the selection is extended.</param>
    /// <returns>The place, or null for other keys.</returns>
    private static CodePosition? Target(CodeEditor editor, Key key, bool isWord, bool isCommand, bool extend)
    {
        var text = editor.Buffer.Text;
        var selection = editor.Buffer.Selection;
        var caret = selection.Caret;
        var collapses = !selection.IsEmpty && !extend && !isWord;
        return key switch
        {
            Key.Left when collapses => selection.Start,
            Key.Right when collapses => selection.End,
            Key.Left or Key.Right when isWord => CodeMotion.Word(text, caret, key is Key.Right),
            Key.Left or Key.Right => CodeMotion.Character(text, caret, key is Key.Right),
            Key.Home => isCommand ? default(CodePosition) : CodeMotion.LineStart(text, caret),
            Key.End => isCommand ? text.End : caret with { Column = text[caret.Line].Length },
            _ => null,
        };
    }

    /// <summary>Maps the arrow keys of macOS to the keys that other systems use.</summary>
    /// <param name="e">Key details.</param>
    /// <returns>The key, and whether it moves by words.</returns>
    private static (Key Key, bool IsWord) Translate(KeyEventArgs e)
    {
        var isWord = (e.KeyModifiers & Hotkeys().WholeWordTextActionModifiers) != 0;
        if (!OperatingSystem.IsMacOS() || (e.KeyModifiers & KeyModifiers.Meta) == 0)
        {
            return (e.Key, isWord);
        }

        var key = e.Key switch
        {
            Key.Left or Key.Up => Key.Home,
            Key.Right or Key.Down => Key.End,
            _ => e.Key,
        };
        return (key, false);
    }

    /// <summary>Handles keys that remove text.</summary>
    /// <param name="editor">Editor.</param>
    /// <param name="e">Key details.</param>
    /// <returns>Whether the key is one of them.</returns>
    private static bool HandleDelete(CodeEditor editor, KeyEventArgs e)
    {
        if (e.Key is not (Key.Back or Key.Delete))
        {
            return false;
        }

        var selection = editor.Buffer.Selection;
        if (!selection.IsEmpty)
        {
            editor.Buffer.Insert(string.Empty);
            editor.Reveal();
            return true;
        }

        var forward = e.Key is Key.Delete;
        var isWord = (e.KeyModifiers & Hotkeys().WholeWordTextActionModifiers) != 0;
        var other = isWord ? CodeMotion.Word(editor.Buffer.Text, selection.Caret, forward) : CodeMotion.Character(editor.Buffer.Text, selection.Caret, forward);
        if (!isWord && !forward)
        {
            other = PreviousStep(editor.Buffer.Text[selection.Caret.Line], selection.Caret) ?? other;
        }

        var range = new CodeRange(selection.Caret, other);
        editor.Buffer.Replace(range.Start, range.End, string.Empty, forward ? CodeEditKind.Delete : CodeEditKind.Backspace);
        editor.Reveal();
        return true;
    }

    /// <summary>Finds the previous indentation step when only blanks come before the caret.</summary>
    /// <param name="line">Line with the caret.</param>
    /// <param name="caret">Place of the caret.</param>
    /// <returns>The place, or null when the caret is not behind blanks.</returns>
    private static CodePosition? PreviousStep(string line, CodePosition caret)
    {
        var isBlank = caret.Column > 1 && !line.AsSpan(0, caret.Column).ContainsAnyExcept(' ');
        return isBlank ? caret with { Column = (caret.Column - 1) / CodeCommands.TabSize * CodeCommands.TabSize } : null;
    }

    /// <summary>Moves the caret to the other bracket of a pair.</summary>
    /// <param name="editor">Editor.</param>
    private static void JumpToBracket(CodeEditor editor)
    {
        if (CodeBrackets.Find(editor.Buffer.Text, editor.States, editor.Syntax, editor.Buffer.Caret) is { } pair)
        {
            editor.Move(pair.Other, false);
        }
    }

    /// <summary>Gets the shortcuts of the operating system.</summary>
    /// <returns>The shortcuts.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static PlatformHotkeyConfiguration Hotkeys() => Avalonia.Application.Current!.PlatformSettings!.HotkeyConfiguration;
}

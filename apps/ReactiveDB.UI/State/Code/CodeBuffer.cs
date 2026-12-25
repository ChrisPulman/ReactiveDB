// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.State.Code;

/// <summary>A text with a selection and its history. Every change goes through this type.</summary>
internal sealed class CodeBuffer : IDisposable
{
    /// <summary>Changes made so far.</summary>
    private readonly CodeHistory _history = new();

    /// <summary>Selection before a command that makes several changes, or null outside of one.</summary>
    private CodeRange? _before;

    /// <summary>Step that receives every change of a command, or null before the first one.</summary>
    private CodeStep? _command;

    /// <summary>Selected text.</summary>
    private CodeRange _selection;

    /// <summary>Gets the text.</summary>
    internal CodeText Text { get; } = new();

    /// <summary>Gets replaced lines, once for each change.</summary>
    internal Signal<CodeSplice> Changed { get; } = new();

    /// <summary>Gets the selection whenever it moves.</summary>
    internal Signal<CodeRange> Moved { get; } = new();

    /// <summary>Gets or sets the selected text. Another selection ends the present word for undo.</summary>
    internal CodeRange Selection
    {
        get => _selection;
        set
        {
            var limited = new CodeRange(Text.Limit(value.Anchor), Text.Limit(value.Caret));
            if (limited == _selection)
            {
                return;
            }

            _selection = limited;
            Moved.OnNext(limited);
        }
    }

    /// <summary>Gets the place where typed text appears.</summary>
    internal CodePosition Caret => _selection.Caret;

    /// <summary>Gets the selected text.</summary>
    internal string Selected => _selection.IsEmpty ? string.Empty : Text.Slice(_selection.Start, _selection.End);

    /// <summary>Gets a value indicating whether a change can be undone.</summary>
    internal bool CanUndo => _history.CanUndo;

    /// <summary>Gets a value indicating whether a change can be repeated.</summary>
    internal bool CanRedo => _history.CanRedo;

    /// <summary>Gets a value indicating whether the text is the same as when it was loaded or saved.</summary>
    internal bool IsSaved => _history.IsSaved;

    /// <inheritdoc/>
    public void Dispose()
    {
        Changed.Dispose();
        Moved.Dispose();
    }

    /// <summary>Shows another text and forgets the history.</summary>
    /// <param name="text">Text.</param>
    internal void Load(string text)
    {
        Text.DetectEnding(text);
        var removed = Text.Count;
        _ = Text.Replace(default, Text.End, text);
        _history.Clear();
        _selection = default;
        Changed.OnNext(new(0, removed, Text.Count));
        Moved.OnNext(_selection);
    }

    /// <summary>Counts the present text as saved.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void MarkSaved() => _history.MarkSaved();

    /// <summary>Replaces the selection with typed text. Typed words are undone word by word.</summary>
    /// <param name="text">Typed characters.</param>
    internal void Type(string text)
    {
        var isWord = !text.AsSpan().ContainsAny(' ', '\n', '\t') && _selection.IsEmpty;
        if (!isWord)
        {
            _history.Close();
        }

        Replace(_selection.Start, _selection.End, text, CodeEditKind.Typing);
    }

    /// <summary>Replaces the selection as one step.</summary>
    /// <param name="text">New text.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Insert(string text) => Replace(_selection.Start, _selection.End, text);

    /// <summary>Replaces a part of the text and moves the caret after it.</summary>
    /// <param name="start">First replaced place.</param>
    /// <param name="end">Place after the last replaced character.</param>
    /// <param name="text">New text.</param>
    /// <param name="kind">Kind of the change.</param>
    internal void Replace(CodePosition start, CodePosition end, string text, CodeEditKind kind = CodeEditKind.Command)
    {
        if (start == end && text.Length == 0)
        {
            return;
        }

        var step = _before is { } before ? _command ??= _history.Begin(CodeEditKind.Command, before) : _history.Begin(kind, _selection);
        var edit = new CodeEdit(start, Text.Slice(start, end), text);
        _history.Add(step, edit);
        _selection = new(Apply(start, end, text));
        step.After = _selection;
        Moved.OnNext(_selection);
    }

    /// <summary>Makes several changes that are undone together.</summary>
    /// <param name="change">Changes the text through this buffer and returns the selection afterwards.</param>
    internal void Change(Func<CodeRange> change)
    {
        if (_before is not null)
        {
            Selection = change();
            return;
        }

        _history.Close();
        _before = _selection;
        try
        {
            Selection = change();
            if (_command is { } step)
            {
                step.After = _selection;
            }
        }
        finally
        {
            _before = null;
            _command = null;
        }
    }

    /// <summary>Takes back the latest step.</summary>
    /// <returns>Whether there was one.</returns>
    internal bool Undo()
    {
        if (_history.Undo() is not { } step)
        {
            return false;
        }

        for (var index = step.Edits.Count - 1; index >= 0; index--)
        {
            var edit = step.Edits[index];
            _ = Apply(edit.Start, EndOf(edit.Start, edit.Inserted), edit.Removed);
        }

        _selection = step.Before;
        Moved.OnNext(_selection);
        return true;
    }

    /// <summary>Repeats the step that was taken back last.</summary>
    /// <returns>Whether there was one.</returns>
    internal bool Redo()
    {
        if (_history.Redo() is not { } step)
        {
            return false;
        }

        foreach (var edit in step.Edits)
        {
            _ = Apply(edit.Start, EndOf(edit.Start, edit.Removed), edit.Inserted);
        }

        _selection = step.After;
        Moved.OnNext(_selection);
        return true;
    }

    /// <summary>Finds the place after a text.</summary>
    /// <param name="start">Place of its first character.</param>
    /// <param name="text">Text.</param>
    /// <returns>The place after its last character.</returns>
    private static CodePosition EndOf(CodePosition start, string text)
    {
        var lines = CodeText.Divide(text);
        return new(start.Line + lines.Count - 1, (lines.Count == 1 ? start.Column : 0) + lines[^1].Length);
    }

    /// <summary>Changes the text and reports the lines.</summary>
    /// <param name="start">First replaced place.</param>
    /// <param name="end">Place after the last replaced character.</param>
    /// <param name="text">New text.</param>
    /// <returns>The place after the new text.</returns>
    private CodePosition Apply(CodePosition start, CodePosition end, string text)
    {
        var last = Text.Replace(start, end, text);
        Changed.OnNext(new(start.Line, end.Line - start.Line + 1, last.Line - start.Line + 1));
        return last;
    }
}

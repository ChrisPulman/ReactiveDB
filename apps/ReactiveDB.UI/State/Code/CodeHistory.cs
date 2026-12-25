// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Remembers changes for undo and redo within a bounded amount of memory.</summary>
internal sealed class CodeHistory
{
    /// <summary>Largest number of steps.</summary>
    private const int MaximumSteps = 2_000;

    /// <summary>Largest number of remembered characters.</summary>
    private const long MaximumSize = 64L << 20;

    /// <summary>Steps that can be undone, followed by steps that can be repeated.</summary>
    private readonly List<CodeStep> _steps = [];

    /// <summary>Number of steps that can be undone.</summary>
    private int _done;

    /// <summary>Characters in all steps.</summary>
    private long _size;

    /// <summary>Latest step when the text was saved, or null when it was saved before the first one.</summary>
    private CodeStep? _saved;

    /// <summary>Whether the saved state can still be reached.</summary>
    private bool _isSavedKnown = true;

    /// <summary>Gets a value indicating whether a step can be undone.</summary>
    internal bool CanUndo => _done != 0;

    /// <summary>Gets a value indicating whether a step can be repeated.</summary>
    internal bool CanRedo => _done != _steps.Count;

    /// <summary>Gets a value indicating whether the text is the same as when it was saved.</summary>
    internal bool IsSaved => _isSavedKnown && ReferenceEquals(_saved, Latest);

    /// <summary>Gets the step that is undone next, or null.</summary>
    private CodeStep? Latest => _done == 0 ? null : _steps[_done - 1];

    /// <summary>Forgets every step and counts the text as saved.</summary>
    internal void Clear()
    {
        _steps.Clear();
        _done = 0;
        _size = 0;
        MarkSaved();
    }

    /// <summary>Counts the present text as saved.</summary>
    internal void MarkSaved()
    {
        Close();
        _saved = Latest;
        _isSavedKnown = true;
    }

    /// <summary>Ends the present step, so that the next change starts another one.</summary>
    internal void Close()
    {
        if (Latest is { } latest)
        {
            latest.IsOpen = false;
        }
    }

    /// <summary>Selects the step that receives a change.</summary>
    /// <param name="kind">Kind of the change.</param>
    /// <param name="selection">Selection before the change.</param>
    /// <returns>The step of the previous change when both belong together, otherwise a new one.</returns>
    internal CodeStep Begin(CodeEditKind kind, CodeRange selection)
    {
        if (Latest is { IsOpen: true } latest && latest.Kind == kind && latest.After == selection && !CanRedo)
        {
            return latest;
        }

        for (var index = _done; index < _steps.Count; index++)
        {
            _size -= _steps[index].Size;
            _isSavedKnown = _isSavedKnown && !ReferenceEquals(_saved, _steps[index]);
        }

        _steps.RemoveRange(_done, _steps.Count - _done);
        var step = new CodeStep(kind, selection);
        _steps.Add(step);
        _done = _steps.Count;
        return step;
    }

    /// <summary>Remembers a change that was made.</summary>
    /// <param name="step">Step from <see cref="Begin"/>.</param>
    /// <param name="edit">Change.</param>
    internal void Add(CodeStep step, in CodeEdit edit)
    {
        step.Add(edit);
        _size += edit.Size;
        var removed = 0;
        while (removed < _steps.Count - 1 && (_size > MaximumSize || _steps.Count - removed > MaximumSteps))
        {
            _size -= _steps[removed].Size;
            _isSavedKnown = _isSavedKnown && _saved is not null && !ReferenceEquals(_saved, _steps[removed]);
            removed++;
        }

        _steps.RemoveRange(0, removed);
        _done -= removed;
    }

    /// <summary>Takes the step to undo.</summary>
    /// <returns>The step, or null.</returns>
    internal CodeStep? Undo()
    {
        Close();
        if (Latest is not { } step)
        {
            return null;
        }

        _done--;
        return step;
    }

    /// <summary>Takes the step to repeat.</summary>
    /// <returns>The step, or null.</returns>
    internal CodeStep? Redo()
    {
        if (!CanRedo)
        {
            return null;
        }

        _done++;
        return _steps[_done - 1];
    }
}

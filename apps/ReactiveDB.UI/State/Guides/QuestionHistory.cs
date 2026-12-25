// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.State.Guides;

/// <summary>Remembers the steps of a question, so that they can be undone and repeated.</summary>
/// <param name="first">First question.</param>
internal sealed class QuestionHistory(Question first)
{
    /// <summary>Largest number of steps.</summary>
    private const int Maximum = 200;

    /// <summary>Questions in the order of the changes.</summary>
    private readonly List<Question> _steps = [first];

    /// <summary>Position of the current question.</summary>
    private int _position;

    /// <summary>Gets the current question.</summary>
    internal Question Current => _steps[_position];

    /// <summary>Adds a step and forgets the undone ones.</summary>
    /// <param name="question">Changed question.</param>
    internal void Add(Question question)
    {
        _steps.RemoveRange(_position + 1, _steps.Count - _position - 1);
        _steps.Add(question);
        if (_steps.Count > Maximum)
        {
            _steps.RemoveAt(0);
        }

        _position = _steps.Count - 1;
    }

    /// <summary>Moves to an earlier or later question.</summary>
    /// <param name="offset">Steps, negative for earlier ones.</param>
    /// <returns>Whether there was such a step.</returns>
    internal bool Move(int offset)
    {
        var position = _position + offset;
        if (position < 0 || position >= _steps.Count)
        {
            return false;
        }

        _position = position;
        return true;
    }
}

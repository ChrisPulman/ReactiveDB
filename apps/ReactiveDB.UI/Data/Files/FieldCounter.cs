// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>Counts how evenly one delimiter splits the lines of a text.</summary>
/// <param name="delimiter">Candidate.</param>
/// <param name="maximumLines">Lines after which the count is complete.</param>
internal sealed class FieldCounter(char delimiter, int maximumLines)
{
    /// <summary>Lines by their number of delimiters.</summary>
    private readonly Dictionary<int, int> _lines = [];

    /// <summary>Counted lines.</summary>
    private int _count;

    /// <summary>Delimiters in the current line.</summary>
    private int _fields;

    /// <summary>Whether the current character is inside quotes.</summary>
    private bool _quoted;

    /// <summary>Previous character, with a line break at the start of a line.</summary>
    private char _previous = '\n';

    /// <summary>Measures a text.</summary>
    /// <param name="text">Complete lines.</param>
    /// <returns>The share of lines that have the most frequent number of fields, or zero when the delimiter is not used.</returns>
    internal double Measure(string text)
    {
        foreach (var character in text)
        {
            if (character is '\r')
            {
                continue;
            }

            Add(character);
            _previous = character;
            if (_count == maximumLines)
            {
                break;
            }
        }

        if (_previous is not '\n')
        {
            EndLine();
        }

        var most = 0;
        foreach (var (fields, lines) in _lines)
        {
            most = fields == 0 ? most : Math.Max(most, lines);
        }

        return _count == 0 ? 0 : (double)most / _count;
    }

    /// <summary>Counts one character.</summary>
    /// <param name="character">Next character.</param>
    private void Add(char character)
    {
        if (character is '"')
        {
            _quoted = !_quoted && (_previous is '\n' or '"' || _previous == delimiter);
            return;
        }

        if (_quoted)
        {
            return;
        }

        _fields += character == delimiter ? 1 : 0;
        if (character is '\n' && _previous is not '\n')
        {
            EndLine();
        }
    }

    /// <summary>Counts the current line and starts another one.</summary>
    private void EndLine()
    {
        _lines[_fields] = _lines.GetValueOrDefault(_fields) + 1;
        _count++;
        _fields = 0;
    }
}

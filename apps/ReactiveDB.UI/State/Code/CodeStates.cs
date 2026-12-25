// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Remembers whether each line starts inside a comment or quoted text. A change reads only the lines that it affects.</summary>
/// <param name="text">Text.</param>
/// <param name="syntax">Language.</param>
internal sealed class CodeStates(CodeText text, CodeSyntax syntax)
{
    /// <summary>State that was never calculated.</summary>
    private const int Unknown = int.MinValue;

    /// <summary>State at the end of each line. Lines after <see cref="_known"/> hold the values from before the latest changes.</summary>
    private readonly List<int> _ends = [.. Enumerable.Repeat(Unknown, text.Count)];

    /// <summary>Lines whose state is valid.</summary>
    private int _known;

    /// <summary>First line from which the states still fit to the text and to each other.</summary>
    private int _same;

    /// <summary>Follows a change of the text.</summary>
    /// <param name="splice">Replaced lines.</param>
    internal void Change(in CodeSplice splice)
    {
        var line = splice.Line;
        var shift = splice.Added - splice.Removed;

        // The states behind the last valid one belong together only from that line on.
        var pending = _known < _ends.Count ? Math.Max(_same, _known) + shift : 0;
        if (shift < 0)
        {
            _ends.RemoveRange(line, -shift);
        }
        else if (shift > 0)
        {
            _ends.InsertRange(line, Enumerable.Repeat(Unknown, shift));
        }

        _same = Math.Max(line + splice.Added, pending);
        _known = Math.Min(_known, line);
    }

    /// <summary>Gets the state at the start of a line.</summary>
    /// <param name="line">Zero-based line.</param>
    /// <returns>State for <see cref="CodeScanner"/>.</returns>
    internal int Start(int line)
    {
        while (_known < line)
        {
            var state = new CodeScanner(syntax, text[_known], _known == 0 ? 0 : _ends[_known - 1]).Finish();
            var isUnchanged = _known >= _same && _ends[_known] == state;
            _ends[_known] = state;
            _known++;
            if (!isUnchanged)
            {
                continue;
            }

            // The rest was read before with this state, so it is still right up to the first line that was never read.
            var unread = _ends.IndexOf(Unknown, _known);
            _known = unread < 0 ? _ends.Count : unread;
            _same = 0;
        }

        return line == 0 ? 0 : _ends[line - 1];
    }
}

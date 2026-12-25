// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Finds brackets that belong together.</summary>
internal static class CodeBrackets
{
    /// <summary>Opening brackets.</summary>
    private const string Opening = "([{";

    /// <summary>Closing brackets in the order of <see cref="Opening"/>.</summary>
    private const string Closing = ")]}";

    /// <summary>Lines searched in one direction.</summary>
    private const int MaximumLines = 5_000;

    /// <summary>Finds the pair of the bracket beside the caret.</summary>
    /// <param name="text">Text.</param>
    /// <param name="states">State of each line.</param>
    /// <param name="syntax">Language.</param>
    /// <param name="caret">Place of the caret.</param>
    /// <returns>The bracket beside the caret and the other one, or null.</returns>
    internal static (CodePosition Bracket, CodePosition Other)? Find(CodeText text, CodeStates states, CodeSyntax syntax, CodePosition caret)
    {
        var line = text[caret.Line];
        for (var column = caret.Column; column >= Math.Max(0, caret.Column - 1); column--)
        {
            if (column >= line.Length || (!Opening.Contains(line[column]) && !Closing.Contains(line[column])))
            {
                continue;
            }

            var bracket = new CodePosition(caret.Line, column);
            if (Match(text, states, syntax, bracket) is { } other)
            {
                return (bracket, other);
            }
        }

        return null;
    }

    /// <summary>Finds the other bracket of a pair.</summary>
    /// <param name="text">Text.</param>
    /// <param name="states">State of each line.</param>
    /// <param name="syntax">Language.</param>
    /// <param name="bracket">Place of a bracket.</param>
    /// <returns>The place of the other one, or null when it is missing or the bracket belongs to quoted text.</returns>
    private static CodePosition? Match(CodeText text, CodeStates states, CodeSyntax syntax, CodePosition bracket)
    {
        var character = text[bracket.Line][bracket.Column];
        var forward = Opening.Contains(character);
        var other = forward ? Closing[Opening.IndexOf(character)] : Opening[Closing.IndexOf(character)];
        var depth = 0;
        foreach (var place in List(text, states, syntax, bracket, other, forward))
        {
            if (depth == 0 && place != bracket)
            {
                return null;
            }

            depth += text[place.Line][place.Column] == character ? 1 : -1;
            if (depth == 0)
            {
                return place;
            }
        }

        return null;
    }

    /// <summary>Lists the brackets of a pair from a place on.</summary>
    /// <param name="text">Text.</param>
    /// <param name="states">State of each line.</param>
    /// <param name="syntax">Language.</param>
    /// <param name="bracket">Place of the first one.</param>
    /// <param name="other">Other bracket of the pair.</param>
    /// <param name="forward">Whether to search towards the end.</param>
    /// <returns>Places in the direction of the search.</returns>
    private static IEnumerable<CodePosition> List(CodeText text, CodeStates states, CodeSyntax syntax, CodePosition bracket, char other, bool forward)
    {
        var step = forward ? 1 : -1;
        var last = Math.Clamp(bracket.Line + (step * MaximumLines), 0, text.Count - 1);
        for (var line = bracket.Line; line != last + step; line += step)
        {
            var columns = Read(text[line], states.Start(line), syntax, text[bracket.Line][bracket.Column], other);
            if (!forward)
            {
                columns.Reverse();
            }

            foreach (var column in columns)
            {
                var place = new CodePosition(line, column);
                if (forward ? place >= bracket : place <= bracket)
                {
                    yield return place;
                }
            }
        }
    }

    /// <summary>Lists the brackets of a line outside of quoted text and comments.</summary>
    /// <param name="line">Line.</param>
    /// <param name="state">State at its start.</param>
    /// <param name="syntax">Language.</param>
    /// <param name="first">One bracket of the pair.</param>
    /// <param name="second">Other bracket of the pair.</param>
    /// <returns>Columns in order.</returns>
    private static List<int> Read(string line, int state, CodeSyntax syntax, char first, char second)
    {
        var result = new List<int>();
        var scanner = new CodeScanner(syntax, line, state);
        while (scanner.MoveNext())
        {
            if (scanner.Current is { Kind: CodeTokenKind.Symbol, Length: 1 } token && (line[token.Start] == first || line[token.Start] == second))
            {
                result.Add(token.Start);
            }
        }

        return result;
    }
}

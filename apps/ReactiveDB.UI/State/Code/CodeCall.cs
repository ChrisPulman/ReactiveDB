// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>A call of a function around a place.</summary>
/// <param name="Name">Name of the function.</param>
/// <param name="Start">Place of its name in the statement.</param>
/// <param name="Argument">Zero-based argument at the place.</param>
internal sealed record CodeCall(string Name, int Start, int Argument)
{
    /// <summary>Finds the innermost call around a place.</summary>
    /// <param name="excerpt">Statement and place.</param>
    /// <param name="functions">Known functions.</param>
    /// <returns>The call, or null.</returns>
    internal static CodeCall? Find(CodeExcerpt excerpt, CodeFunctions functions)
    {
        var (tokens, text) = (excerpt.Tokens, excerpt.Text);
        var (depth, argument) = (0, 0);
        for (var index = tokens.FindLastIndex(token => token.End <= excerpt.Offset); index > 0; index--)
        {
            var token = tokens[index];
            if (token.Is(text, "("))
            {
                var name = tokens[index - 1];
                if (depth == 0 && functions.Find(CodeNames.Unquote(name.In(text))) is { } function)
                {
                    return new(function.Name, name.Start, argument);
                }

                argument = depth == 0 ? 0 : argument;
                depth = Math.Max(0, depth - 1);
            }
            else if (token.Is(text, ")"))
            {
                depth++;
            }
            else if (depth == 0 && token.Is(text, ","))
            {
                argument++;
            }
        }

        return null;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Separates macro arguments without splitting nested SQL values.</summary>
internal static class SqlMacroSyntax
{
    /// <summary>Returns the name assignment position outside literals and nested expressions.</summary>
    /// <param name="text">One validated argument.</param>
    /// <returns>First assignment or minus one.</returns>
    internal static int Assignment(string text)
    {
        var span = text.AsSpan();
        var end = span.IndexOfAny("('\"[{");
        var prefix = end < 0 ? span : span[..end];
        var colon = prefix.IndexOf(":=", StringComparison.Ordinal);
        return colon >= 0 ? colon : prefix.IndexOf("=>", StringComparison.Ordinal);
    }

    /// <summary>Splits top-level arguments or declarations.</summary>
    /// <param name="text">Argument or declaration text.</param>
    /// <param name="declarations">Keep projection commas in unparenthesized table queries.</param>
    /// <returns>Trimmed SQL fragments.</returns>
    /// <exception cref="FormatException">An expression is empty or unbalanced.</exception>
    internal static string[] Split(string text, bool declarations = false)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        List<string>? parts = null;
        Stack<char>? stack = null;
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var c = text[index];
            if (c is '\'' or '"')
            {
                index = EndQuote(text, index);
            }
            else if (Separate(c, ref stack) && IsBoundary(text, index + 1, declarations))
            {
                (parts ??= []).Add(Fragment(text, start, index));
                start = index + 1;
            }
        }

        if (stack is { Count: > 0 })
        {
            throw new FormatException("Unclosed delimiter in macro.");
        }

        var last = Fragment(text, start, text.Length);
        return parts is null ? [last] : [.. parts, last];
    }

    /// <summary>Tracks paired delimiters and finds commas at depth zero.</summary>
    /// <param name="c">Current character.</param>
    /// <param name="stack">Expected closing characters.</param>
    /// <returns>Whether this is an outer comma.</returns>
    /// <exception cref="FormatException">A closing delimiter has no matching opening delimiter.</exception>
    private static bool Separate(char c, ref Stack<char>? stack)
    {
        const string openings = "([{";
        const string closings = ")]}";
        var position = openings.IndexOf(c, StringComparison.Ordinal);
        if (position >= 0)
        {
            (stack ??= new()).Push(closings[position]);
        }
        else if (closings.Contains(c, StringComparison.Ordinal) && (stack is not { Count: > 0 } || stack.Pop() != c))
        {
            throw new FormatException("Mismatched delimiter in macro.");
        }

        return c == ',' && stack is not { Count: > 0 };
    }

    /// <summary>Identifies a second signature after a top-level comma.</summary>
    /// <param name="text">Declaration text.</param>
    /// <param name="start">Start after comma.</param>
    /// <param name="declarations">Whether a declaration is being read.</param>
    /// <returns>Whether this separates two expressions or signatures.</returns>
    private static bool IsBoundary(string text, int start, bool declarations)
    {
        var rest = text.AsSpan(start).TrimStart();
        return !declarations || rest.IsEmpty || rest[0] == '(';
    }

    /// <summary>Reads a nonempty expression.</summary>
    /// <param name="text">Source SQL.</param>
    /// <param name="start">First position.</param>
    /// <param name="end">Exclusive end.</param>
    /// <returns>Expression text.</returns>
    /// <exception cref="FormatException">An expression is empty.</exception>
    private static string Fragment(string text, int start, int end)
    {
        var part = text.AsSpan(start, end - start).Trim();
        return part.IsEmpty ? throw new FormatException("Missing macro expression.") : part.ToString();
    }

    /// <summary>Skips quoted text, including doubled quotes.</summary>
    /// <param name="text">Source SQL.</param>
    /// <param name="start">Opening quote.</param>
    /// <returns>Closing quote index.</returns>
    /// <exception cref="FormatException">The text is unterminated.</exception>
    private static int EndQuote(string text, int start)
    {
        var quote = text[start];
        for (var index = start + 1; index < text.Length; index++)
        {
            if (text[index] != quote)
            {
                continue;
            }

            if (index + 1 == text.Length || text[index + 1] != quote)
            {
                return index;
            }

            index++;
        }

        throw new FormatException("Unterminated macro literal.");
    }
}

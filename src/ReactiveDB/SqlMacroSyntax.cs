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
        var end = 0;
        while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_'))
        {
            end++;
        }

        var tail = text.AsSpan(end).TrimStart();
        return tail.StartsWith(":=") || tail.StartsWith("=>") ? text.Length - tail.Length : -1;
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
            else if (c is '(' or '[' or '{')
            {
                (stack ??= new()).Push(c switch { '(' => ')', '[' => ']', _ => '}' });
            }
            else if (c is ')' or ']' or '}')
            {
                if (stack is not { Count: > 0 } || stack.Pop() != c)
                {
                    throw new FormatException("Mismatched delimiter in macro.");
                }
            }
            else if (c == ',' && stack is not { Count: > 0 } && (!declarations || IsSignature(text, index + 1)))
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

    /// <summary>Identifies a second signature after a top-level comma.</summary>
    /// <param name="text">Declaration text.</param>
    /// <param name="start">Start after comma.</param>
    /// <returns>Whether a parenthesized parameter list followed by AS begins here.</returns>
    private static bool IsSignature(string text, int start)
    {
        var rest = text.AsSpan(start).TrimStart();
        if (rest.IsEmpty || rest[0] != '(')
        {
            return rest.IsEmpty;
        }

        var value = rest.ToString();
        var tokens = SqlTokens.Tokenize(value);
        var close = SqlTokens.Matching(tokens, 0);
        return close >= 0 && SqlTokens.Text(value, tokens[close + 1]).Equals("AS", StringComparison.OrdinalIgnoreCase);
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
            if (text[index] == quote)
            {
                if (index + 1 == text.Length || text[index + 1] != quote)
                {
                    return index;
                }

                index++;
            }
        }

        throw new FormatException("Unterminated macro literal.");
    }
}

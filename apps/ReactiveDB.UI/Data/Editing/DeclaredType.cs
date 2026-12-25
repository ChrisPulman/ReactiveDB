// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>A column type split into its name and arguments.</summary>
/// <param name="Name">Name in uppercase with single spaces and without arguments, such as "TIMESTAMP WITH TIME ZONE".</param>
/// <param name="Arguments">Arguments in order, without the quotes of text.</param>
/// <param name="IsList">Whether the type is a list or array of another type.</param>
internal sealed record DeclaredType(string Name, IReadOnlyList<string> Arguments, bool IsList)
{
    /// <summary>Splits a type as a source writes it.</summary>
    /// <param name="text">Declared type.</param>
    /// <returns>The parts.</returns>
    internal static DeclaredType Parse(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.EndsWith(']'))
        {
            return new(trimmed.ToUpperInvariant(), [], true);
        }

        var open = trimmed.IndexOf('(', StringComparison.Ordinal);
        if (open < 0)
        {
            return new(Words(trimmed), [], false);
        }

        var arguments = new List<string>();
        var close = Split(trimmed, open + 1, arguments);
        return new(Words($"{trimmed[..open]} {trimmed[Math.Min(close + 1, trimmed.Length)..]}"), arguments, false);
    }

    /// <summary>Reads a numeric argument.</summary>
    /// <param name="index">Zero-based argument.</param>
    /// <returns>The number, or zero when it is absent or not a number.</returns>
    internal int Number(int index) =>
        index < Arguments.Count && int.TryParse(Arguments[index], CultureInfo.InvariantCulture, out var number) ? number : 0;

    /// <summary>Normalizes a name.</summary>
    /// <param name="text">Words.</param>
    /// <returns>Uppercase words separated by one space.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Words(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    /// <summary>Splits arguments at commas outside quotes and nested parentheses.</summary>
    /// <param name="text">Declared type.</param>
    /// <param name="start">First character after the opening parenthesis.</param>
    /// <param name="arguments">Destination.</param>
    /// <returns>The position of the closing parenthesis, or the end of the text.</returns>
    private static int Split(string text, int start, List<string> arguments)
    {
        var depth = 0;
        var quoted = false;
        var from = start;
        for (var index = start; index < text.Length; index++)
        {
            var character = text[index];

            // A doubled quote closes and opens the text again, which leaves the state unchanged.
            quoted ^= character is '\'';
            if (quoted)
            {
                continue;
            }

            if (depth == 0 && character is ',' or ')')
            {
                arguments.Add(Unquote(text[from..index].Trim()));
                from = index + 1;
            }

            depth += Nesting(character);
            if (depth < 0)
            {
                return index;
            }
        }

        return text.Length;
    }

    /// <summary>Measures how a character changes the nesting.</summary>
    /// <param name="character">Character outside quotes.</param>
    /// <returns>One, minus one or zero.</returns>
    private static int Nesting(char character) => character switch
    {
        '(' => 1,
        ')' => -1,
        _ => 0,
    };

    /// <summary>Removes the quotes of a text argument.</summary>
    /// <param name="argument">Argument as written.</param>
    /// <returns>Its value.</returns>
    private static string Unquote(string argument) => argument is ['\'', .., '\''] ? argument[1..^1].Replace("''", "'", StringComparison.Ordinal) : argument;
}

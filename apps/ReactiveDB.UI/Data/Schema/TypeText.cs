// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A declared type separated into its name and arguments, so that different spellings of one type compare equal.</summary>
/// <param name="Name">Name in lower case, with aliases resolved.</param>
/// <param name="Arguments">Length, or precision and scale, or an empty string.</param>
internal readonly record struct TypeText(string Name, string Arguments)
{
    /// <inheritdoc/>
    public override string ToString() => Arguments.Length == 0 ? Name : $"{Name}({Arguments})";

    /// <summary>Reads a declared type.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="aliases">Standard spelling of each alias, including implied arguments.</param>
    /// <returns>The separated type.</returns>
    internal static TypeText Parse(string type, FrozenDictionary<string, string> aliases)
    {
        var parsed = Separate(type);
        if (aliases.TryGetValue(parsed.Name, out var standard))
        {
            var resolved = Separate(standard);
            parsed = parsed with { Name = resolved.Name, Arguments = parsed.Arguments.Length == 0 ? resolved.Arguments : parsed.Arguments };
        }

        return aliases.TryGetValue(parsed.ToString(), out var special) ? Separate(special) : parsed;
    }

    /// <summary>Separates the first parenthesized group from the other words.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>The separated type.</returns>
    private static TypeText Separate(string type)
    {
        var words = new List<string>();
        var arguments = string.Empty;
        var start = -1;
        var tokens = new SqlTokens(type);
        while (tokens.MoveNext())
        {
            if (tokens.Depth == 0 && tokens.Is("(") && arguments.Length == 0)
            {
                start = tokens.End;
            }
            else if (tokens.Depth == 0 && tokens.Is(")") && start >= 0)
            {
                arguments = type[start..tokens.Start].Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
                start = -1;
            }
            else if (start < 0)
            {
                words.Add(tokens.Kind is SqlTokenKind.Word ? tokens.Name.ToLowerInvariant() : tokens.Current.ToString());
            }
        }

        return new(string.Join(' ', words).Replace(" [ ]", "[]", StringComparison.Ordinal), arguments);
    }
}

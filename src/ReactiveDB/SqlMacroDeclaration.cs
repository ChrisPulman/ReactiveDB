// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Validates and formats individual macro declarations.</summary>
internal static class SqlMacroDeclaration
{
    /// <summary>Parses a parameter list and its scalar or table body.</summary>
    /// <param name="name">Macro name used for recursion validation.</param>
    /// <param name="text">Declaration starting with its parameter list.</param>
    /// <returns>The validated signature.</returns>
    /// <exception cref="FormatException">The declaration is invalid or recursive.</exception>
    internal static SqlMacroSignature Parse(string name, string text)
    {
        text = text.Trim();
        var tokens = SqlTokens.Tokenize(text);
        if (tokens.Count < 2 || SqlTokens.Text(text, tokens[0]) != "(")
        {
            throw new FormatException("Expected macro parameters.");
        }

        var close = SqlTokens.Matching(tokens, 0);
        if (close < 0)
        {
            throw new FormatException("Unclosed macro parameters.");
        }

        var entries = SqlMacroSyntax.Split(text[1..tokens[close].Start]);
        var parameters = new string[entries.Length];
        var defaults = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < entries.Length; index++)
        {
            var assignment = SqlMacroSyntax.Assignment(entries[index]);
            var parameter = (assignment < 0 ? entries[index] : entries[index][..assignment]).Trim();
            if (parameter.Length == 0 || !parameter.All(character => char.IsLetterOrDigit(character) || character == '_') || !names.Add(parameter))
            {
                throw new FormatException($"Macro '{name}' has an invalid or duplicate parameter.");
            }

            parameters[index] = parameter;
            if (assignment >= 0)
            {
                var value = entries[index][(assignment + 2)..].Trim();
                if (value.Length == 0 || SqlMacroExpander.Calls(value, name))
                {
                    throw new FormatException($"Macro '{name}' has an empty or recursive default.");
                }

                defaults.Add(value);
            }
            else if (defaults.Count != 0)
            {
                throw new FormatException("Required parameters must precede optional parameters.");
            }
        }

        var remainder = text[(tokens[close].Start + tokens[close].Length)..].TrimStart();
        if (!Keyword(remainder, "AS"))
        {
            throw new FormatException("Expected AS after macro parameters.");
        }

        var body = remainder[2..].Trim();
        var table = Keyword(body, "TABLE");
        if (table)
        {
            body = body[5..].Trim();
        }

        if (body.Length == 0 || SqlMacroExpander.Calls(body, name))
        {
            throw new FormatException($"Macro '{name}' has an empty or recursive body.");
        }

        return new(parameters, defaults.ToArray(), table, body);
    }

    /// <summary>Formats a declaration in the catalog's canonical form.</summary>
    /// <param name="signature">Validated signature.</param>
    /// <returns>Parameter list followed by the body.</returns>
    internal static string Format(SqlMacroSignature signature)
    {
        var parameters = signature.Parameters.Select((parameter, index) => index < signature.Required ? parameter : $"{parameter} := {signature.Defaults[index - signature.Required]}");
        return $"({string.Join(", ", parameters)}) AS {(signature.Table ? "TABLE " : string.Empty)}{signature.Body}";
    }

    /// <summary>Checks a leading keyword with an identifier boundary.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="keyword">Expected keyword.</param>
    /// <returns>Whether the keyword starts the text.</returns>
    private static bool Keyword(string text, string keyword) =>
        text.StartsWith(keyword, StringComparison.OrdinalIgnoreCase) &&
        (text.Length == keyword.Length || (!char.IsLetterOrDigit(text[keyword.Length]) && text[keyword.Length] != '_'));
}

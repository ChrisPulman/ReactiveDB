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

        // Both the creation grammar and the overload separator require the opening
        // parenthesis. Split has already validated all matching delimiters.
        var close = SqlTokens.Matching(tokens, 0);
        var entries = SqlMacroSyntax.Split(text[1..tokens[close].Start]);
        var (parameters, defaults) = Parameters(name, entries);

        var remainder = text[(tokens[close].Start + tokens[close].Length)..].TrimStart();
        if (!Keyword(remainder, "AS"))
        {
            throw new FormatException("Expected AS after macro parameters.");
        }

        var body = remainder["AS".Length..].Trim();
        var table = Keyword(body, "TABLE");
        if (table)
        {
            body = body["TABLE".Length..].Trim();
        }

        if (body.Length == 0 || SqlMacroExpander.Calls(body, name))
        {
            throw new FormatException($"Macro '{name}' has an empty or recursive body.");
        }

        return new(parameters, defaults, table, body);
    }

    /// <summary>Formats a declaration in the catalog's canonical form.</summary>
    /// <param name="signature">Validated signature.</param>
    /// <returns>Parameter list followed by the body.</returns>
    internal static string Format(SqlMacroSignature signature)
    {
        var parameters = new string[signature.Parameters.Length];
        for (var index = 0; index < parameters.Length; index++)
        {
            var parameter = signature.Parameters[index];
            parameters[index] = index < signature.Required ? parameter : $"{parameter} := {signature.Defaults[index - signature.Required]}";
        }

        return $"({string.Join(", ", parameters)}) AS {(signature.Table ? "TABLE " : string.Empty)}{signature.Body}";
    }

    /// <summary>Validates names and trailing defaults.</summary>
    /// <param name="name">Macro name.</param>
    /// <param name="entries">Parameter declarations.</param>
    /// <returns>Names and defaults.</returns>
    /// <exception cref="FormatException">An argument name or default is invalid.</exception>
    private static (string[] Parameters, string[] Defaults) Parameters(string name, string[] entries)
    {
        var parameters = new string[entries.Length];
        var defaults = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < entries.Length; index++)
        {
            var assignment = SqlMacroSyntax.Assignment(entries[index]);
            var parameter = (assignment < 0 ? entries[index] : entries[index][..assignment]).Trim();
            if (parameter.Length == 0 || !Identifier(parameter) || !names.Add(parameter))
            {
                throw new FormatException($"Macro '{name}' has an invalid or duplicate parameter.");
            }

            parameters[index] = parameter;
            if (assignment >= 0)
            {
                var value = entries[index][(assignment + ":=".Length)..].Trim();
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

        return (parameters, defaults.ToArray());
    }

    /// <summary>Checks an unquoted parameter identifier.</summary>
    /// <param name="text">Candidate identifier.</param>
    /// <returns>Whether the characters form an identifier.</returns>
    private static bool Identifier(string text)
    {
        var hasName = false;
        foreach (var character in text)
        {
            if (!char.IsLetterOrDigit(character) && character != '_')
            {
                return false;
            }

            hasName |= !char.IsDigit(character);
        }

        return hasName;
    }

    /// <summary>Checks a leading keyword with an identifier boundary.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="keyword">Expected keyword.</param>
    /// <returns>Whether the keyword starts the text.</returns>
    private static bool Keyword(string text, string keyword) =>
        text.StartsWith(keyword, StringComparison.OrdinalIgnoreCase)
        && (text.Length == keyword.Length || (!char.IsLetterOrDigit(text[keyword.Length]) && text[keyword.Length] != '_'));
}

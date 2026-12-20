// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds positional and named macro arguments to one signature.</summary>
internal static class SqlMacroArguments
{
    /// <summary>Selects a signature by supplied count and orders arguments by parameter.</summary>
    /// <param name="macro">Called macro.</param>
    /// <param name="supplied">Already split argument expressions.</param>
    /// <param name="arguments">Ordered expressions with omitted defaults filled.</param>
    /// <returns>The selected signature.</returns>
    /// <exception cref="FormatException">The count, ordering, names or expressions are invalid.</exception>
    internal static SqlMacroSignature Bind(SqlMacro macro, string[] supplied, out string[] arguments)
    {
        SqlMacroSignature? selected = null;
        foreach (var candidate in macro.Signatures)
        {
            if (supplied.Length >= candidate.Required && supplied.Length <= candidate.Parameters.Length)
            {
                selected = candidate;
                break;
            }
        }

        var signature = selected ?? throw new FormatException($"Macro '{macro.Name}' has no signature accepting {supplied.Length} arguments.");
        var named = false;
        foreach (var expression in supplied)
        {
            if (string.IsNullOrWhiteSpace(expression))
            {
                throw new FormatException($"Macro '{macro.Name}' has an empty argument.");
            }

            if (SqlMacroSyntax.Assignment(expression) >= 0)
            {
                named = true;
            }
            else if (named)
            {
                throw new FormatException($"Macro '{macro.Name}' requires positional arguments before named arguments.");
            }
        }

        if (!named && supplied.Length == signature.Parameters.Length)
        {
            arguments = supplied;
            return signature;
        }

        arguments = new string[signature.Parameters.Length];
        for (var index = 0; index < supplied.Length; index++)
        {
            var expression = supplied[index];
            var assignment = SqlMacroSyntax.Assignment(expression);
            var parameter = index;
            if (assignment >= 0)
            {
                var name = expression.AsSpan(0, assignment).Trim();
                parameter = -1;
                for (var position = 0; position < signature.Parameters.Length; position++)
                {
                    if (name.Equals(signature.Parameters[position], StringComparison.OrdinalIgnoreCase))
                    {
                        parameter = position;
                        break;
                    }
                }

                expression = expression[(assignment + 2)..].Trim();
                if (parameter < 0 || expression.Length == 0)
                {
                    throw new FormatException($"Macro '{macro.Name}' has an unknown parameter or empty named argument.");
                }
            }

            if (arguments[parameter] is not null)
            {
                throw new FormatException($"Macro '{macro.Name}' supplies parameter '{signature.Parameters[parameter]}' more than once.");
            }

            arguments[parameter] = expression;
        }

        for (var index = 0; index < arguments.Length; index++)
        {
            if (arguments[index] is not null)
            {
                continue;
            }

            if (index < signature.Required)
            {
                throw new FormatException($"Macro '{macro.Name}' requires parameter '{signature.Parameters[index]}'.");
            }

            arguments[index] = signature.Defaults[index - signature.Required];
        }

        return signature;
    }
}

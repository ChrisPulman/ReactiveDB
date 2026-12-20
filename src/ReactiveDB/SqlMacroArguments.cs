// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds positional and named macro arguments to one signature.</summary>
internal static class SqlMacroArguments
{
    /// <summary>Length of either named assignment operator.</summary>
    private const int AssignmentLength = 2;

    /// <summary>Selects a signature by supplied count and orders arguments by parameter.</summary>
    /// <param name="macro">Called macro.</param>
    /// <param name="supplied">Already split argument expressions.</param>
    /// <param name="arguments">Ordered expressions with omitted defaults filled.</param>
    /// <returns>The selected signature.</returns>
    /// <exception cref="FormatException">The count, ordering, names or expressions are invalid.</exception>
    internal static SqlMacroSignature Bind(SqlMacro macro, string[] supplied, out string[] arguments)
    {
        var signature = Select(macro, supplied.Length);
        if (!HasNamedArguments(macro, supplied) && supplied.Length == signature.Parameters.Length)
        {
            arguments = supplied;
            return signature;
        }

        arguments = new string[signature.Parameters.Length];
        for (var index = 0; index < supplied.Length; index++)
        {
            BindArgument(macro, signature, supplied[index], index, arguments);
        }

        FillDefaults(macro, signature, arguments);
        return signature;
    }

    /// <summary>Finds the signature accepting the supplied count.</summary>
    /// <param name="macro">Called macro.</param>
    /// <param name="count">Supplied argument count.</param>
    /// <returns>Selected overload.</returns>
    /// <exception cref="FormatException">No overload accepts the supplied argument count.</exception>
    private static SqlMacroSignature Select(SqlMacro macro, int count)
    {
        foreach (var candidate in macro.Signatures)
        {
            if (count < candidate.Required || count > candidate.Parameters.Length)
            {
                continue;
            }

            return candidate;
        }

        throw new FormatException($"Macro '{macro.Name}' has no signature accepting {count} arguments.");
    }

    /// <summary>Validates ordering and reports whether named arguments occur.</summary>
    /// <param name="macro">Called macro.</param>
    /// <param name="supplied">Supplied SQL expressions.</param>
    /// <returns>Whether the call includes named arguments.</returns>
    /// <exception cref="FormatException">A positional argument follows a named argument.</exception>
    private static bool HasNamedArguments(SqlMacro macro, string[] supplied)
    {
        var named = false;
        foreach (var expression in supplied)
        {
            if (SqlMacroSyntax.Assignment(expression) >= 0)
            {
                named = true;
                continue;
            }

            if (named)
            {
                throw new FormatException($"Macro '{macro.Name}' requires positional arguments before named arguments.");
            }
        }

        return named;
    }

    /// <summary>Stores one positional or named expression and rejects duplicates.</summary>
    /// <param name="macro">Called macro.</param>
    /// <param name="signature">Selected overload.</param>
    /// <param name="expression">Supplied argument.</param>
    /// <param name="parameter">Positional index.</param>
    /// <param name="arguments">Expressions in parameter order.</param>
    /// <exception cref="FormatException">The argument is empty or repeated.</exception>
    private static void BindArgument(SqlMacro macro, SqlMacroSignature signature, string expression, int parameter, string[] arguments)
    {
        var assignment = SqlMacroSyntax.Assignment(expression);
        if (assignment >= 0)
        {
            parameter = FindParameter(macro, signature, expression.AsSpan(0, assignment).Trim());
            expression = expression[(assignment + AssignmentLength)..].Trim();
            if (expression.Length == 0)
            {
                throw new FormatException($"Macro '{macro.Name}' has an empty named argument.");
            }
        }

        if (arguments[parameter] is not null)
        {
            throw new FormatException($"Macro '{macro.Name}' supplies parameter '{signature.Parameters[parameter]}' more than once.");
        }

        arguments[parameter] = expression;
    }

    /// <summary>Resolves a named parameter using case insensitive matching.</summary>
    /// <param name="macro">Called macro.</param>
    /// <param name="signature">Selected overload.</param>
    /// <param name="name">Requested parameter name.</param>
    /// <returns>Position of the named parameter.</returns>
    /// <exception cref="FormatException">The name is unknown.</exception>
    private static int FindParameter(SqlMacro macro, SqlMacroSignature signature, ReadOnlySpan<char> name)
    {
        for (var position = 0; position < signature.Parameters.Length; position++)
        {
            if (!name.Equals(signature.Parameters[position], StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return position;
        }

        throw new FormatException($"Macro '{macro.Name}' has an unknown named parameter.");
    }

    /// <summary>Fills omitted optional parameters and rejects missing required parameters.</summary>
    /// <param name="macro">Called macro.</param>
    /// <param name="signature">Selected overload.</param>
    /// <param name="arguments">Expressions in parameter order.</param>
    /// <exception cref="FormatException">A required parameter was omitted.</exception>
    private static void FillDefaults(SqlMacro macro, SqlMacroSignature signature, string[] arguments)
    {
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
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Identifies names declared by enclosing SQL lambdas.</summary>
internal static class SqlMacroLambdaScope
{
    /// <summary>Number of tokens preceding the first function operand.</summary>
    private const int OperandOffset = 2;

    /// <summary>Checks whether a token belongs to a lambda declaring the supplied name.</summary>
    /// <param name="body">Macro body.</param>
    /// <param name="tokens">Body tokens.</param>
    /// <param name="index">Candidate token index.</param>
    /// <param name="name">Macro parameter name.</param>
    /// <returns>Whether the candidate is shadowed by a lambda declaration.</returns>
    internal static bool Shadows(string body, List<SqlToken> tokens, int index, string name)
    {
        for (var function = 0; function < index; function++)
        {
            if (FunctionShadows(body, tokens, index, name, function))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks one potential lambda function invocation.</summary>
    /// <param name="body">Macro body.</param>
    /// <param name="tokens">Body tokens.</param>
    /// <param name="index">Candidate index.</param>
    /// <param name="name">Candidate name.</param>
    /// <param name="function">Potential function index.</param>
    /// <returns>Whether this invocation shadows the name.</returns>
    private static bool FunctionShadows(string body, List<SqlToken> tokens, int index, string name, int function)
    {
        if (tokens[function].Kind != SqlTokenKind.Word || tokens[function + 1].Kind != SqlTokenKind.Open)
        {
            return false;
        }

        var identifier = SqlTokens.Upper(body, tokens[function]);
        var columns = identifier == "COLUMNS";
        if (!columns && !SqlLambda.Supports(identifier))
        {
            return false;
        }

        var close = SqlTokens.Matching(tokens, function + 1);
        if (close <= index)
        {
            return false;
        }

        var start = function + OperandOffset;
        if (!columns)
        {
            start = ArgumentEnd(body, tokens, start, close) + 1;
        }

        if (start >= close || index < start)
        {
            return false;
        }

        return HeaderShadows(body, tokens, index, name, start, close);
    }

    /// <summary>Checks the declaration and body of one lambda.</summary>
    /// <param name="body">Macro body.</param>
    /// <param name="tokens">Body tokens.</param>
    /// <param name="index">Candidate index.</param>
    /// <param name="name">Candidate name.</param>
    /// <param name="start">Declaration start.</param>
    /// <param name="close">Invocation end.</param>
    /// <returns>Whether the declaration shadows the candidate.</returns>
    private static bool HeaderShadows(string body, List<SqlToken> tokens, int index, string name, int start, int close)
    {
        var offset = tokens[start].Start;
        var header = SqlLambda.Header.Match(body, offset, body.Length - offset);
        if (!header.Success || !header.Groups["args"].Value.Split(',', StringSplitOptions.TrimEntries).Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        var expression = start;
        while (expression < close && tokens[expression].Start < offset + header.Length)
        {
            expression++;
        }

        return index < ArgumentEnd(body, tokens, expression, close);
    }

    /// <summary>Locates a separator outside nested expression delimiters.</summary>
    /// <param name="body">SQL source.</param>
    /// <param name="tokens">Source tokens.</param>
    /// <param name="start">First operand token.</param>
    /// <param name="close">Enclosing closing parenthesis.</param>
    /// <returns>Separator or closing parenthesis index.</returns>
    private static int ArgumentEnd(string body, List<SqlToken> tokens, int start, int close)
    {
        var depth = 0;
        for (var current = start; current < close; current++)
        {
            var token = tokens[current];
            if (token.Kind is SqlTokenKind.Text or SqlTokenKind.Quoted)
            {
                continue;
            }

            var text = SqlTokens.Text(body, token);
            if ("([{".Contains(text, StringComparison.Ordinal))
            {
                depth++;
            }
            else if (")]}".Contains(text, StringComparison.Ordinal))
            {
                depth--;
            }
            else if (token.Kind == SqlTokenKind.Comma && depth == 0)
            {
                return current;
            }
        }

        return close;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One macro overload with an optional suffix of default expressions.</summary>
/// <param name="Parameters">Ordered names.</param>
/// <param name="Defaults">Defaults for the final parameters.</param>
/// <param name="Table">Whether this signature returns rows.</param>
/// <param name="Body">SQL body.</param>
/// <param name="Types">Validated SQL cast targets, omitted for untyped arguments.</param>
internal sealed record SqlMacroSignature(string[] Parameters, string[] Defaults, bool Table, string Body, string?[]? Types = null)
{
    /// <summary>Opening and closing parentheses around an expansion.</summary>
    private const int Wrappers = 2;

    /// <summary>Substitution sites in source order, compiled once per definition.</summary>
    private readonly (SqlToken Token, int Position, string Prefix, string Suffix)[] _sites = Compile(Parameters, Body, Types);

    /// <summary>Gets the minimum number of arguments.</summary>
    internal int Required => Parameters.Length - Defaults.Length;

    /// <summary>Writes the expanded body and parenthesized arguments into one string.</summary>
    /// <param name="arguments">Ordered call expressions.</param>
    /// <param name="remaining">Available characters for this pass.</param>
    /// <returns>SQL text ready for subsequent expansion or binding.</returns>
    /// <exception cref="FormatException">The replacement exceeds the pass budget.</exception>
    internal string Substitute(string[] arguments, int remaining = SqlMacroExpander.MaximumCharacters)
    {
        long size = Body.Length + Wrappers;
        foreach (var (token, position, opening, closing) in _sites)
        {
            size += (long)arguments[position].Length + opening.Length + closing.Length - token.Length;
        }

        if (size > remaining)
        {
            throw new FormatException("Macro expansion exceeds the character budget.");
        }

        return string.Create((int)size, (Body, Sites: _sites, Arguments: arguments), static (destination, state) =>
        {
            var source = 0;
            destination[0] = '(';
            destination = destination[1..];
            foreach (var (token, position, opening, closing) in state.Sites)
            {
                var prefix = state.Body.AsSpan(source, token.Start - source);
                prefix.CopyTo(destination);
                destination = destination[prefix.Length..];
                opening.AsSpan().CopyTo(destination);
                var expression = state.Arguments[position];
                expression.AsSpan().CopyTo(destination[opening.Length..]);
                destination = destination[(expression.Length + opening.Length)..];
                closing.AsSpan().CopyTo(destination);
                destination = destination[closing.Length..];
                source = token.Start + token.Length;
            }

            state.Body.AsSpan(source).CopyTo(destination);
            destination[^1] = ')';
        });
    }

    /// <summary>Identifies parameter references excluding qualified names and named call labels.</summary>
    /// <param name="parameters">Parameter names.</param>
    /// <param name="body">Unexpanded SQL body.</param>
    /// <param name="types">Cast targets by position.</param>
    /// <returns>Occurrences to replace.</returns>
    private static (SqlToken Token, int Position, string Prefix, string Suffix)[] Compile(string[] parameters, string body, string?[]? types)
    {
        var sites = new List<(SqlToken, int, string, string)>();
        var tokens = SqlTokens.Tokenize(body);
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            var token = tokens[index];
            if (!IsReference(body, tokens, index))
            {
                continue;
            }

            var name = SqlIdentifier.Decode(SqlTokens.Text(body, token));
            var position = Array.FindIndex(parameters, parameter => parameter.Equals(name, StringComparison.OrdinalIgnoreCase));
            var tail = body.AsSpan(tokens[index + 1].Start);
            if (position >= 0 && !tail.StartsWith(":=") && !tail.StartsWith("=>")
                && !SqlMacroLambdaScope.Shadows(body, tokens, index, name)
                && !SqlMacroComprehensionScope.Shadows(body, tokens, index, name))
            {
                sites.Add(types?[position] is { } type
                    ? (token, position, "CAST((", $") AS {type})")
                    : (token, position, "(", ")"));
            }
        }

        return [.. sites];
    }

    /// <summary>Distinguishes unqualified references from names introduced by the body.</summary>
    /// <param name="body">Macro body.</param>
    /// <param name="tokens">Parsed SQL tokens.</param>
    /// <param name="index">Potential reference.</param>
    /// <returns>Whether the name is in an expression position.</returns>
    private static bool IsReference(string body, List<SqlToken> tokens, int index)
    {
        if (tokens[index].Kind is not (SqlTokenKind.Word or SqlTokenKind.Quoted)
            || tokens[index + 1].Kind is SqlTokenKind.Open or SqlTokenKind.Dot)
        {
            return false;
        }

        if (index == 0)
        {
            return true;
        }

        var previous = tokens[index - 1];
        return previous.Kind != SqlTokenKind.Dot && !body.AsSpan(previous.Start, previous.Length).Equals("AS", StringComparison.OrdinalIgnoreCase);
    }
}

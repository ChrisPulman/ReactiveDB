// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One macro overload with an optional suffix of default expressions.</summary>
/// <param name="Parameters">Ordered names.</param>
/// <param name="Defaults">Defaults for the final parameters.</param>
/// <param name="Table">Whether this signature returns rows.</param>
/// <param name="Body">SQL body.</param>
internal sealed record SqlMacroSignature(string[] Parameters, string[] Defaults, bool Table, string Body)
{
    /// <summary>Opening and closing parentheses around an expansion.</summary>
    private const int Wrappers = 2;

    /// <summary>Substitution sites in source order, compiled once per definition.</summary>
    private readonly (SqlToken Token, int Position)[] _sites = Compile(Parameters, Body);

    /// <summary>Gets the minimum number of arguments.</summary>
    internal int Required => Parameters.Length - Defaults.Length;

    /// <summary>Writes the expanded body and parenthesized arguments into one string.</summary>
    /// <param name="arguments">Ordered call expressions.</param>
    /// <returns>SQL text ready for subsequent expansion or binding.</returns>
    internal string Substitute(string[] arguments)
    {
        var size = Body.Length + Wrappers;
        foreach (var (token, position) in _sites)
        {
            size = checked(size + arguments[position].Length + Wrappers - token.Length);
        }

        return string.Create(size, (Body, Sites: _sites, Arguments: arguments), static (destination, state) =>
        {
            var source = 0;
            destination[0] = '(';
            destination = destination[1..];
            foreach (var (token, position) in state.Sites)
            {
                var prefix = state.Body.AsSpan(source, token.Start - source);
                prefix.CopyTo(destination);
                destination = destination[prefix.Length..];
                destination[0] = '(';
                var expression = state.Arguments[position];
                expression.AsSpan().CopyTo(destination[1..]);
                destination[expression.Length + 1] = ')';
                destination = destination[(expression.Length + Wrappers)..];
                source = token.Start + token.Length;
            }

            state.Body.AsSpan(source).CopyTo(destination);
            destination[^1] = ')';
        });
    }

    /// <summary>Identifies parameter references excluding qualified names and named call labels.</summary>
    /// <param name="parameters">Parameter names.</param>
    /// <param name="body">Unexpanded SQL body.</param>
    /// <returns>Occurrences to replace.</returns>
    private static (SqlToken Token, int Position)[] Compile(string[] parameters, string body)
    {
        var sites = new List<(SqlToken, int)>();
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
            if (position >= 0 && !tail.StartsWith(":=") && !tail.StartsWith("=>"))
            {
                sites.Add((token, position));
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

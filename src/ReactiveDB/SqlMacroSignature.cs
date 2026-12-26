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

    /// <summary>Gets whether scalar argument sites may need an explicit outer owner.</summary>
    internal bool HasSubquery { get; } = !Table && SqlSubqueries.Find(Body, -1, leading: true) is not null;

    /// <summary>Qualifies free column references for the correlation binder.</summary>
    /// <param name="argument">One argument expression.</param>
    /// <param name="owner">Visible source name.</param>
    /// <returns>The argument with explicit column owners.</returns>
    internal static string Qualify(string argument, string owner)
    {
        var tokens = SqlTokens.Tokenize(argument);
        var edits = new List<SqlEdit>();
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            var token = tokens[index];
            var name = SqlTokens.Text(argument, token);
            if (IsReference(argument, tokens, index) && !char.IsDigit(name[0])
                && !SqlTokenize.RecognizedKeywords.Contains(name)
                && !SqlMacroLambdaScope.Shadows(argument, tokens, index, name)
                && !SqlMacroComprehensionScope.Shadows(argument, tokens, index, name))
            {
                edits.Add(new(token.Start, token.Length, $"{owner}.{name}"));
            }
        }

        return SqlTokens.Apply(argument, edits);
    }

    /// <summary>Writes the expanded body and parenthesized arguments into one string.</summary>
    /// <param name="arguments">Ordered call expressions.</param>
    /// <param name="remaining">Available characters for this pass.</param>
    /// <returns>SQL text ready for subsequent expansion or binding.</returns>
    /// <exception cref="FormatException">The replacement exceeds the pass budget.</exception>
    internal string Substitute(string[] arguments, int remaining = SqlMacroExpander.MaximumCharacters)
    {
        var body = AvoidCapture(arguments);
        var sites = ReferenceEquals(body, Body) ? _sites : Compile(Parameters, body, Types);
        long size = body.Length + Wrappers;
        foreach (var (token, position, opening, closing) in sites)
        {
            size += (long)arguments[position].Length + opening.Length + closing.Length - token.Length;
        }

        if (size > remaining)
        {
            throw new FormatException("Macro expansion exceeds the character budget.");
        }

        return string.Create((int)size, (Body: body, Sites: sites, Arguments: arguments), static (destination, state) =>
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

    /// <summary>Collects unqualified names from caller expressions.</summary>
    /// <param name="arguments">Ordered arguments.</param>
    /// <returns>Names that could collide with a local binding.</returns>
    private static HashSet<string> CallerNames(string[] arguments)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var argument in arguments)
        {
            var input = SqlTokens.Tokenize(argument);
            for (var index = 0; index < input.Count - 1; index++)
            {
                if (IsReference(argument, input, index))
                {
                    _ = names.Add(SqlIdentifier.Decode(SqlTokens.Text(argument, input[index])));
                }
            }
        }

        return names;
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
            if (position >= 0 && IsFree(body, tokens, index, name))
            {
                sites.Add(types?[position] is { } type
                    ? (token, position, "CAST((", $") AS {type})")
                    : (token, position, "(", ")"));
            }
        }

        return [.. sites];
    }

    /// <summary>Excludes named arguments and names declared by an inner scope.</summary>
    /// <param name="body">Macro body.</param>
    /// <param name="tokens">Parsed SQL tokens.</param>
    /// <param name="index">Potential reference.</param>
    /// <param name="name">Parameter name.</param>
    /// <returns>Whether substitution is allowed.</returns>
    private static bool IsFree(string body, List<SqlToken> tokens, int index, string name)
    {
        var tail = body.AsSpan(tokens[index + 1].Start);
        return !tail.StartsWith(":=") && !tail.StartsWith("=>")
            && !SqlMacroLambdaScope.Shadows(body, tokens, index, name)
            && !SqlMacroComprehensionScope.Shadows(body, tokens, index, name)
            && !SqlMacroQueryScope.Shadows(body, tokens, index, name);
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

    /// <summary>Renames local bindings before inserting arguments, leaving their sources and sibling expressions alone.</summary>
    /// <param name="arguments">Expressions in caller scope.</param>
    /// <returns>The original body or a capture-free equivalent.</returns>
    private string AvoidCapture(string[] arguments)
    {
        if (!Body.Contains('[') && !Body.Contains("lambda", StringComparison.OrdinalIgnoreCase) && !Body.Contains("->", StringComparison.Ordinal))
        {
            return Body;
        }

        var names = CallerNames(arguments);
        var tokens = SqlTokens.Tokenize(Body);
        var edits = new List<SqlEdit>();
        var replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            var token = tokens[index];
            var name = SqlIdentifier.Decode(SqlTokens.Text(Body, token));
            if (!names.Contains(name) || !IsReference(Body, tokens, index)
                || (!SqlMacroLambdaScope.Shadows(Body, tokens, index, name) && !SqlMacroComprehensionScope.Shadows(Body, tokens, index, name)))
            {
                continue;
            }

            ref var replacement = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(replacements, name, out _);
            replacement ??= FreshName(names, replacements.Count - 1);
            edits.Add(new(token.Start, token.Length, replacement));
        }

        return SqlTokens.Apply(Body, edits);
    }

    /// <summary>Chooses a name absent from both lexical scopes.</summary>
    /// <param name="names">Caller names.</param>
    /// <param name="index">Local binding number.</param>
    /// <returns>A fresh identifier.</returns>
    private string FreshName(HashSet<string> names, int index)
    {
        var suffix = 0;
        var candidate = $"__macro_local_{index}";
        while (names.Contains(candidate) || Body.Contains(candidate, StringComparison.OrdinalIgnoreCase))
        {
            suffix++;
            candidate = $"__macro_local_{index}_{suffix}";
        }

        return candidate;
    }
}

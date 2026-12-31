// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Separates source-qualified accessors from visible output names.</summary>
internal static class SqlProjection
{
    /// <summary>Expression capture in an explicit alias.</summary>
    private const string Input = "input";

    /// <summary>Label capture in an explicit alias.</summary>
    private const string Output = "output";

    /// <summary>Resolves the correlation name of a source.</summary>
    /// <param name="statement">Selection.</param>
    /// <param name="right">Use the joined source.</param>
    /// <returns>Alias or original relation name.</returns>
    internal static string Source(Match statement, bool right)
    {
        var alias = statement.Groups[right ? "rightAlias" : "alias"];
        var source = alias.Success ? alias.Value : statement.Groups[right ? "right" : "table"].Value;
        return source[(source.LastIndexOf('.') + 1)..];
    }

    /// <summary>Registers qualified names and expands wildcard projections.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="statement">Selection.</param>
    /// <param name="selected">Raw projection.</param>
    /// <param name="columns">Input schema.</param>
    /// <param name="mapping">Binding scope.</param>
    /// <param name="visible">Optional joined wildcard.</param>
    /// <returns>Expressions with output labels.</returns>
    internal static string[] Bind<T>(Match statement, string selected, IReadOnlyDictionary<string, Func<T, object?>> columns, Dictionary<string, Func<T, object?>> mapping, string[]? visible)
    {
        if (visible is null && statement.ValueSpan.Contains('.'))
        {
            Qualify(statement, columns, mapping);
        }

        return selected == "*" && visible is null ? [.. columns.Keys] : Project(selected, columns.Keys, mapping, visible);
    }

    /// <summary>Registers qualified accessors for a single input.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="statement">Current selection.</param>
    /// <param name="columns">Unqualified input columns.</param>
    /// <param name="mapping">Binding scope.</param>
    internal static void Qualify<T>(Match statement, IReadOnlyDictionary<string, Func<T, object?>> columns, Dictionary<string, Func<T, object?>> mapping)
    {
        var source = Source(statement, false);
        foreach (var column in columns)
        {
            mapping.Add($"{source}.{column.Key}", column.Value);
        }
    }

    /// <summary>Resolves aliases against the original input so aliases cannot shadow later inputs.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="names">Expressions replaced with output labels.</param>
    /// <param name="mapping">Original input bindings.</param>
    /// <param name="outer">Optional lateral binding scope.</param>
    /// <param name="queries">Original aliases for rewritten positional projections.</param>
    /// <returns>Accessors for projections and ordering.</returns>
    internal static Dictionary<string, Func<T, object?>> BindAliases<T>(
        string[] names,
        Dictionary<string, Func<T, object?>> mapping,
        SqlCorrelation? outer = null,
        SqlSubqueries? queries = null)
    {
        Dictionary<string, Func<T, object?>>? aliases = null;
        for (var index = 0; index < names.Length; index++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(names[index]);
            var input = alias.Success ? alias.Groups[Input].Value : names[index];
            var output = SqlIdentifier.Decode(alias.Success ? alias.Groups[Output].Value : input);
            if (!alias.Success && mapping.ContainsKey(input))
            {
                continue;
            }

            aliases ??= new(mapping, StringComparer.OrdinalIgnoreCase);
            aliases[output] = mapping.TryGetValue(SqlIdentifier.Decode(input), out var read)
                ? read
                : new SqlExpression<T>(input, mapping) { Outer = outer, OutputAlias = SqlSubqueries.WrittenAlias(queries, alias.Success ? output : null) }.Bind();
            names[index] = output;
        }

        return aliases ?? mapping;
    }

    /// <summary>Assigns distinct storage keys to repeated output labels before binding their selectors.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="expressions">Expanded projection expressions in source order.</param>
    /// <param name="columns">Available input names.</param>
    /// <param name="statement">Query text containing user-written names.</param>
    /// <returns>Original output aliases by the storage keys assigned to repeated labels.</returns>
    internal static Dictionary<string, string?>? Disambiguate<T>(string[] expressions, Dictionary<string, Func<T, object?>> columns, ReadOnlySpan<char> statement)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string?>? written = null;
        for (var index = 0; index < expressions.Length; index++)
        {
            var expression = expressions[index];
            var alias = SqlGrammar.ColumnAlias.Match(expression);
            var label = SqlIdentifier.Decode(alias.Success ? alias.Groups[Output].Value : expression);
            if (seen.Add(SqlQuotedNames.Decode(label)))
            {
                continue;
            }

            var key = $"__rdb_insert_{index}";
            var suffix = 0;
            while (columns.ContainsKey(key) || statement.Contains(key, StringComparison.OrdinalIgnoreCase))
            {
                suffix++;
                key = $"__rdb_insert_{index}_{suffix}";
            }

            var input = alias.Success ? alias.Groups[Input].Value : expression;
            expressions[index] = $"{input} AS {key}";
            (written ??= []).Add(key, alias.Success ? label : null);
        }

        return written;
    }

    /// <summary>Translates qualified order terms to their labels after grouping or windowing.</summary>
    /// <param name="order">Final ordering.</param>
    /// <param name="expressions">Select list before output binding.</param>
    /// <returns>Order terms referencing projected labels.</returns>
    internal static string OutputOrder(string order, string[] expressions)
    {
        if (!order.Contains('.'))
        {
            return order;
        }

        var terms = order.Split(',', StringSplitOptions.TrimEntries);
        foreach (var expression in expressions)
        {
            var alias = SqlGrammar.ColumnAlias.Match(expression);
            var input = alias.Groups[Input].Value;
            if (!input.Contains('.'))
            {
                continue;
            }

            for (var index = 0; index < terms.Length; index++)
            {
                var term = terms[index];
                if (term.StartsWith(input, StringComparison.OrdinalIgnoreCase) && (term.Length == input.Length || char.IsWhiteSpace(term[input.Length])))
                {
                    terms[index] = string.Concat(alias.Groups[Output].ValueSpan, term.AsSpan(input.Length));
                }
            }
        }

        return string.Join(',', terms);
    }

    /// <summary>Resolves the selected names without exposing hidden accessors.</summary>
    /// <typeparam name="T">Input type.</typeparam>
    /// <param name="selected">Raw projection.</param>
    /// <param name="columns">Unqualified names.</param>
    /// <param name="mapping">Source bindings.</param>
    /// <param name="visible">Joined wildcard projection.</param>
    /// <returns>Expressions in projection order.</returns>
    private static string[] Project<T>(string selected, IEnumerable<string> columns, Dictionary<string, Func<T, object?>> mapping, string[]? visible)
    {
        var expressions = SqlStructProjection.Expand(selected, SqlGrammar.Split(selected), mapping);

        if (SqlColumns.Required(selected))
        {
            var expansion = new SqlColumns(new(visible ?? columns, mapping.Keys, visible is not null));
            return Label(expansion.Project(expressions), mapping);
        }

        if (!selected.Contains('.') && Array.IndexOf(expressions, "*") < 0)
        {
            return expressions;
        }

        var expanded = new List<string>(expressions.Length);
        foreach (var expression in expressions)
        {
            if (expression == "*")
            {
                expanded.AddRange(visible ?? columns);
            }
            else if (expression.EndsWith(".*", StringComparison.Ordinal))
            {
                Expand(expression, (IEnumerable<string>?)visible ?? mapping.Keys, expanded);
            }
            else
            {
                expanded.Add(expression);
            }
        }

        return Label(expanded, mapping);
    }

    /// <summary>Expands a qualified wildcard in source order.</summary>
    /// <param name="expression">Qualified star.</param>
    /// <param name="names">Binding names.</param>
    /// <param name="expanded">Output projection.</param>
    /// <exception cref="ArgumentException">Unknown qualifier.</exception>
    private static void Expand(string expression, IEnumerable<string> names, List<string> expanded)
    {
        var count = expanded.Count;
        var prefix = expression[..^1];
        foreach (var name in names)
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                expanded.Add(name);
            }
        }

        if (expanded.Count == count)
        {
            throw new ArgumentException("Unknown wildcard qualifier.", nameof(expression));
        }
    }

    /// <summary>Labels direct qualified references and numbers colliding output names.</summary>
    /// <typeparam name="T">Input type.</typeparam>
    /// <param name="expressions">Expanded projection.</param>
    /// <param name="mapping">Available bindings.</param>
    /// <returns>Projection with implicit column labels.</returns>
    private static string[] Label<T>(List<string> expressions, Dictionary<string, Func<T, object?>> mapping)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < expressions.Count; index++)
        {
            var expression = expressions[index];
            var dot = expression.IndexOf('.');
            if (dot < 0 || !mapping.ContainsKey(expression))
            {
                _ = used.Add(expression);
                continue;
            }

            var name = expression[(dot + 1)..];
            var label = name;
            var suffix = 1;
            while (!used.Add(label))
            {
                label = $"{name}_{suffix}";
                suffix++;
            }

            expressions[index] = $"{expression} AS {label}";
        }

        return [.. expressions];
    }
}

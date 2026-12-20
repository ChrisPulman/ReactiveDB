// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Expands fields of statically bound structs before list expansion.</summary>
internal static class SqlStructProjection
{
    /// <summary>Projects struct fields in place while retaining scalar and list expressions.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="selected">Select list.</param>
    /// <param name="expressions">Original expressions.</param>
    /// <param name="mapping">Source and field readers.</param>
    /// <returns>Expanded select list.</returns>
    internal static string[] Expand<T>(string selected, string[] expressions, Dictionary<string, Func<T, object?>> mapping)
    {
        if (!selected.Contains("unnest", StringComparison.OrdinalIgnoreCase) && !selected.Contains(".*", StringComparison.Ordinal))
        {
            return expressions;
        }

        List<string>? result = null;
        for (var i = 0; i < expressions.Length; i++)
        {
            var expression = expressions[i];
            var reader = Resolve(expression, mapping, out var depth, out var modifiers);
            if (reader is null)
            {
                result?.Add(expression);
                continue;
            }

            result ??= [.. expressions.AsSpan(0, i)];
            var previous = result.Count;
            reader.Expand(depth, mapping, result);
            if (modifiers.Length != 0)
            {
                ApplyModifiers(modifiers, result, previous);
            }
        }

        return result?.ToArray() ?? expressions;
    }

    /// <summary>Applies ordinary wildcard modifiers to expanded struct fields.</summary>
    /// <param name="modifiers">Modifier suffix.</param>
    /// <param name="expanded">Bound field projections.</param>
    /// <param name="first">Start of this struct in the select list.</param>
    private static void ApplyModifiers(string modifiers, List<string> expanded, int first)
    {
        var fields = new List<SqlField>(expanded.Count - first);
        for (var i = first; i < expanded.Count; i++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(expanded[i]);
            var name = SqlIdentifier.Decode(alias.Groups["output"].Value);
            fields.Add(new(name, alias.Groups["input"].Value, name));
        }

        SqlStar.Modify(fields, modifiers);
        expanded.RemoveRange(first, expanded.Count - first);
        foreach (var field in fields)
        {
            expanded.Add($"{field.Value} AS {SqlIdentifier.Quote(field.Name)}");
        }
    }

    /// <summary>Recognizes expressions that may produce a struct schema.</summary>
    /// <param name="operand">First argument of UNNEST.</param>
    /// <returns>Whether the expression needs scalar binding to discover its type.</returns>
    private static bool Computed(string operand)
    {
        if (operand.StartsWith("struct_", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var length = operand.AsSpan().IndexOfAny("( \t\r\n");
        if (length < 0)
        {
            return false;
        }

        var name = operand.AsSpan(0, length);
        return name.Equals("IF", StringComparison.OrdinalIgnoreCase)
            || name.Equals("CASE", StringComparison.OrdinalIgnoreCase)
            || name.Equals("COALESCE", StringComparison.OrdinalIgnoreCase)
            || name.Equals("DATE_PART", StringComparison.OrdinalIgnoreCase)
            || name.Equals("DATEPART", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Identifies a complete struct wildcard or top-level UNNEST.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="expression">Projection term.</param>
    /// <param name="mapping">Available readers.</param>
    /// <param name="depth">Requested field expansion depth.</param>
    /// <param name="modifiers">Wildcard modifier clauses, if present.</param>
    /// <returns>Struct reader, or null for other terms.</returns>
    private static SqlStructReader<T>? Resolve<T>(string expression, Dictionary<string, Func<T, object?>> mapping, out int depth, out string modifiers)
    {
        const string wildcard = ".*";
        depth = 1;
        modifiers = string.Empty;
        var start = expression.IndexOf('(');
        var target = start < 0 ? expression.AsSpan() : expression.AsSpan(0, start);
        var star = target.IndexOf(wildcard, StringComparison.Ordinal);
        if (star >= 0)
        {
            modifiers = expression[(star + wildcard.Length)..].Trim();
            return SqlStructReader<T>.Resolve(mapping, expression[..star])?.Target as SqlStructReader<T>;
        }

        if (start < 0 || !expression.AsSpan(0, start).TrimEnd().Equals("unnest", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var alias = SqlGrammar.ColumnAlias.Match(expression);
        var input = alias.Success ? alias.Groups["input"].Value : expression;
        var end = SqlNesting.Close(input, start + 1);
        if (end != input.Length - 1)
        {
            return null;
        }

        var args = SqlGrammar.Split(input[(start + 1)..end]);
        var operand = args[0];
        var read = Computed(operand)
            ? new SqlExpression<T>(operand, mapping).Bind()
            : SqlStructReader<T>.Resolve(mapping, operand);

        depth = SqlUnnestSyntax.Depth(args, false);
        return read?.Target as SqlStructReader<T>;
    }
}

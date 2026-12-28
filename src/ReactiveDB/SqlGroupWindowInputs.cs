// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Evaluates dependent scalar window inputs while their completed group is current.</summary>
/// <param name="queries">Dependent group operands.</param>
/// <param name="project">Registers an expression in the aggregate output.</param>
internal sealed class SqlGroupWindowInputs(SqlSubqueries queries, Func<string, string> project)
{
    /// <summary>Replaces complete window arguments and filters with captured scalar results.</summary>
    /// <param name="text">Expression containing window calls.</param>
    /// <returns>Expression over captured scalar window inputs.</returns>
    internal string Rewrite(string text)
    {
        if (!queries.ContainsGroupOperand(text))
        {
            return text;
        }

        var edits = new List<SqlEdit>();
        foreach (var window in SqlWindowExpressions.Find(text))
        {
            var call = SqlGrammar.WindowCall.Match(text.Substring(window.Start, window.Length));
            var arguments = call.Groups["args"];
            edits.Add(new(window.Start + arguments.Index, arguments.Length, Arguments(arguments.Value)));
            var predicate = call.Groups["predicate"];
            if (predicate.Success)
            {
                edits.Add(new(window.Start + predicate.Index, predicate.Length, Scalar(predicate.Value)));
            }

            var specification = call.Groups["spec"];
            if (specification.Success)
            {
                edits.Add(new(window.Start + specification.Index, specification.Length, Specification(specification.Value)));
            }
        }

        return SqlTokens.Apply(text, edits);
    }

    /// <summary>Captures dependent partition, ordering and frame-distance expressions.</summary>
    /// <param name="text">Window specification.</param>
    /// <returns>Specification over materialized scalar group expressions.</returns>
    internal string Specification(string text)
    {
        if (!queries.ContainsGroupOperand(text))
        {
            return text;
        }

        var prefix = text;
        var frame = SqlWindowBounds.Parse(ref prefix);
        var suffix = text[prefix.Length..];
        if (frame.LowerExpression is { } lower)
        {
            suffix = suffix.Replace(lower, Scalar(lower), StringComparison.Ordinal);
        }

        if (frame.UpperExpression is { } upper)
        {
            suffix = suffix.Replace(upper, Scalar(upper), StringComparison.Ordinal);
        }

        var order = SqlGrammar.SplitOrdering(ref prefix);
        const string partition = "PARTITION BY ";
        if (prefix.StartsWith(partition, StringComparison.OrdinalIgnoreCase))
        {
            prefix = $"{partition}{Arguments(prefix[partition.Length..])}";
        }

        var ordering = order is null ? string.Empty : $" ORDER BY {Ordering(order)}";
        return $"{prefix}{ordering}{suffix}";
    }

    /// <summary>Preserves DISTINCT, ALL and null-treatment modifiers around scalar arguments.</summary>
    /// <param name="text">Complete argument list.</param>
    /// <returns>Arguments over captured completed-group results.</returns>
    private string Arguments(string text)
    {
        var prefix = string.Empty;
        var suffix = string.Empty;
        var arguments = text.Trim();
        if (arguments.StartsWith("DISTINCT ", StringComparison.OrdinalIgnoreCase) || arguments.StartsWith("ALL ", StringComparison.OrdinalIgnoreCase))
        {
            var end = arguments.IndexOf(' ') + 1;
            prefix = arguments[..end];
            arguments = arguments[end..];
        }

        if (arguments.EndsWith(" IGNORE NULLS", StringComparison.OrdinalIgnoreCase) || arguments.EndsWith(" RESPECT NULLS", StringComparison.OrdinalIgnoreCase))
        {
            var end = arguments.LastIndexOf(' ', arguments.LastIndexOf(' ') - 1);
            suffix = arguments[end..];
            arguments = arguments[..end];
        }

        var order = SqlGrammar.SplitOrdering(ref arguments);
        var values = SqlGrammar.Split(arguments);
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = Scalar(values[index]);
        }

        var ordering = order is null ? string.Empty : $" ORDER BY {Ordering(order)}";
        return $"{prefix}{string.Join(", ", values)}{ordering}{suffix}";
    }

    /// <summary>Captures ordering expressions while preserving direction and null placement.</summary>
    /// <param name="text">Aggregate argument ordering.</param>
    /// <returns>Ordering over captured scalar expressions.</returns>
    private string Ordering(string text)
    {
        var terms = SqlGrammar.Split(text);
        for (var index = 0; index < terms.Length; index++)
        {
            var term = terms[index];
            var key = SqlGrammar.OrderTerm.Match(term).Groups["key"];
            terms[index] = string.Concat(Scalar(key.Value), term.AsSpan(key.Length));
        }

        return string.Join(", ", terms);
    }

    /// <summary>Publishes a complete scalar expression rather than retaining disposable membership inputs.</summary>
    /// <param name="text">Scalar window input.</param>
    /// <returns>Captured operand name, or the original independent expression.</returns>
    private string Scalar(string text) => queries.ContainsGroupOperand(text) ? SqlIdentifier.Quote(project(text)) : text;
}

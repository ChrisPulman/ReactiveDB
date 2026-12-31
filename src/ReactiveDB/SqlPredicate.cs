// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds SQL Boolean expressions once, preserving unknown results until the filter boundary.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="scalar">Shared scalar token cursor.</param>
/// <param name="compare">Comparison for non-null values.</param>
/// <param name="embedded">Whether the predicate occurs inside a scalar expression.</param>
internal sealed class SqlPredicate<T>(SqlExpression<T> scalar, Comparison<object?> compare, bool embedded)
{
    /// <summary>Upper bound on recursive calls and nested delegate invocations.</summary>
    private const int MaximumTerms = 256;

    /// <summary>Remaining predicate complexity budget.</summary>
    private int _remaining = MaximumTerms;

    /// <summary>Initializes a new instance of the <see cref="SqlPredicate{T}"/> class.</summary>
    /// <param name="text">Complete predicate text.</param>
    /// <param name="columns">Available column expressions.</param>
    /// <param name="compare">Comparison for non-null values.</param>
    /// <param name="aggregate">Optional binder for reductions in HAVING.</param>
    internal SqlPredicate(
        string text,
        Dictionary<string, Func<T, object?>> columns,
        Comparison<object?> compare,
        Func<string, string?, Func<T, object?>>? aggregate = null)
        : this(new SqlExpression<T>(text, columns, true, aggregate), compare, false)
    {
    }

    /// <summary>Parses the entire expression and resolves its column references.</summary>
    /// <returns>A three-valued predicate.</returns>
    internal Func<T, bool?> Bind()
    {
        scalar.Advance();
        var result = Disjunction();
        Require(string.Empty);
        return result;
    }

    /// <summary>Combines conjunctions, skipping the right side when the left side is true.</summary>
    /// <param name="first">Optional scalar already consumed by the projection parser.</param>
    /// <returns>The OR expression.</returns>
    internal Func<T, bool?> Disjunction(Func<T, object?>? first = null)
    {
        var result = Conjunction(first);
        while (Take("OR"))
        {
            var left = result;
            var right = Conjunction();
            result = row =>
            {
                var value = left(row);
                return value == true ? true : value | right(row);
            };
        }

        return result;
    }

    /// <summary>Searches the list, preserving unknown if no match is found and a comparison was unknown.</summary>
    /// <param name="value">Left operand.</param>
    /// <param name="list">Bound list expressions.</param>
    /// <param name="comparisons">Bound comparison policies for the list elements.</param>
    /// <param name="row">Input row.</param>
    /// <returns>SQL membership result.</returns>
    private static bool? Contains(object? value, List<Func<T, object?>> list, Comparison<object?>[] comparisons, T row)
    {
        bool? found = false;
        for (var index = 0; index < list.Count; index++)
        {
            var other = list[index](row);
            found |= value is null || other is null ? null : comparisons[index](value, other) == 0;
            if (found == true)
            {
                break;
            }
        }

        return found;
    }

    /// <summary>Combines factors, skipping the right side when the left side is false.</summary>
    /// <param name="first">Optional bound scalar at the start of the first comparison.</param>
    /// <returns>The AND expression.</returns>
    private Func<T, bool?> Conjunction(Func<T, object?>? first = null)
    {
        var result = first is null ? Factor() : CompareOperand(first);
        while (Take("AND"))
        {
            var left = result;
            var right = Factor();
            result = row =>
            {
                var value = left(row);
                return value == false ? false : value & right(row);
            };
        }

        return result;
    }

    /// <summary>Resolves negation, grouping and comparisons in precedence order.</summary>
    /// <returns>A single factor.</returns>
    /// <exception cref="FormatException">The expression exceeds the nesting budget.</exception>
    private Func<T, bool?> Factor()
    {
        if (embedded)
        {
            scalar.ConsumeTerm();
        }

        _remaining--;
        if (_remaining < 0)
        {
            throw new FormatException("SQL predicate is too complex.") { Data = { [nameof(SqlDiagnosticCategory.ResourceLimit)] = true } };
        }

        if (Take("NOT"))
        {
            var operand = Factor();
            return row => !operand(row);
        }

        if (Is("(") && scalar.IsGroup())
        {
            scalar.Advance();
            var inner = Disjunction();
            Require(")");
            return inner;
        }

        return CompareOperand(scalar.Operand(embedded));
    }

    /// <summary>Completes a comparison that starts with a bound scalar.</summary>
    /// <param name="left">First operand.</param>
    /// <returns>Comparison or bare Boolean value.</returns>
    private Func<T, bool?> CompareOperand(Func<T, object?> left) => Take("IS") ? Identity(left) : Comparison(left);

    /// <summary>Parses null, truth and distinctness tests.</summary>
    /// <param name="left">Input value.</param>
    /// <returns>A two-valued test even for unknown inputs.</returns>
    private Func<T, bool?> Identity(Func<T, object?> left)
    {
        var invert = Take("NOT");
        if (Take("DISTINCT"))
        {
            Require("FROM");
            var other = scalar.Operand(embedded);
            var comparison = SqlCollatedReader<T>.Compare(left, other, compare);
            return row => (comparison(left(row), other(row)) != 0) != invert;
        }

        if (Take("NULL") || Take("UNKNOWN"))
        {
            return row => (left(row) is null) != invert;
        }

        var expected = Take("TRUE");
        if (!expected)
        {
            Require("FALSE");
        }

        return row => ((bool?)left(row) == expected) != invert;
    }

    /// <summary>Parses a comparison, range or membership predicate.</summary>
    /// <param name="left">Left operand.</param>
    /// <returns>The bound comparison.</returns>
    private Func<T, bool?> Comparison(Func<T, object?> left)
    {
        var negate = Take("NOT");
        if (Take("BETWEEN"))
        {
            var atLeast = SqlGrammar.Operators[">="];
            var atMost = SqlGrammar.Operators["<="];
            var lower = scalar.Operand(embedded);
            Require("AND");
            var upper = scalar.Operand(embedded);
            var lowerComparison = SqlCollatedReader<T>.Compare(left, lower, compare);
            var upperComparison = SqlCollatedReader<T>.Compare(left, upper, compare);
            return row =>
            {
                var value = left(row);
                var low = lower(row);
                var high = upper(row);
                return ((value is null || low is null ? (bool?)null : atLeast(lowerComparison(value, low)))
                    & (value is null || high is null ? (bool?)null : atMost(upperComparison(value, high)))) ^ negate;
            };
        }

        var patternComparison = PatternComparison(left, negate);
        if (patternComparison is not null)
        {
            return patternComparison;
        }

        if (negate || Is("IN"))
        {
            Require("IN");
            Require("(");
            if (scalar.Current.StartsWith('@'))
            {
                var set = scalar.Operand(embedded);
                Require(")");
                var policy = SqlCollatedReader<T>.Resolve(left, set);
                return row => ((SqlMembership)set(row)!).Contains(left(row), policy.Current) ^ negate;
            }

            var list = new List<Func<T, object?>>();
            do
            {
                list.Add(scalar.Operand(embedded));
            }
            while (Take(","));
            Require(")");
            var comparisons = new Comparison<object?>[list.Count];
            for (var index = 0; index < list.Count; index++)
            {
                comparisons[index] = SqlCollatedReader<T>.Compare(left, list[index], compare);
            }

            return row => Contains(left(row), list, comparisons, row) ^ negate;
        }

        return Binary(left);
    }

    /// <summary>Binds pattern comparisons when the current token starts one.</summary>
    /// <param name="left">Input operand.</param>
    /// <param name="negate">Whether to negate the result.</param>
    /// <returns>The bound comparison, or null for another operator.</returns>
    private Func<T, bool?>? PatternComparison(Func<T, object?> left, bool negate)
    {
        if (Take("SIMILAR"))
        {
            Require("TO");
            const string similar = "SIMILAR TO";
            var input = SqlCollatedCall.Reject(similar, left);
            var pattern = SqlCollatedCall.Reject(similar, scalar.Operand(embedded));
            return row => SqlSimilar.Match(input(row), pattern(row)) ^ negate;
        }

        if (Take("GLOB") || Take("~~~"))
        {
            const string glob = "GLOB";
            var input = SqlCollatedCall.Reject(glob, left);
            var pattern = SqlCollatedCall.Reject(glob, scalar.Operand(embedded));
            return row => SqlLike.Glob(input(row), pattern(row)) ^ negate;
        }

        return LikeComparison(left, negate) ?? OperatorComparison(left, negate);
    }

    /// <summary>Binds LIKE, ILIKE and their operator spellings.</summary>
    /// <param name="left">Input operand.</param>
    /// <param name="negate">Whether to negate the result.</param>
    /// <returns>The bound comparison, or null for another operator.</returns>
    private Func<T, bool?>? LikeComparison(Func<T, object?> left, bool negate)
    {
        var insensitive = Is("ILIKE") || Is("~~*") || Is("!~~*");
        if (!insensitive && !Is("LIKE") && !Is("~~") && !Is("!~~"))
        {
            return null;
        }

        negate ^= scalar.Current[0] == '!';
        scalar.Advance();
        var pattern = scalar.Operand(embedded);
        var escape = Take("ESCAPE") ? SqlCollatedCall.Reject("An escape character", scalar.Operand(embedded)) : static _ => string.Empty;
        var transform = SqlCollatedCall.Transform(insensitive ? "ILIKE" : "LIKE", SqlCollatedReader<T>.Resolve(left, pattern));
        return row => SqlLike.Match(left(row), pattern(row), escape(row), insensitive, transform) ^ negate;
    }

    /// <summary>Binds the prefix and regular expression operators to their functions.</summary>
    /// <param name="left">Input operand.</param>
    /// <param name="negate">Whether to negate the result.</param>
    /// <returns>The bound comparison, or null for another operator.</returns>
    private Func<T, bool?>? OperatorComparison(Func<T, object?> left, bool negate)
    {
        var prefix = Is("^@");
        if (!prefix && !Is("~") && !Is("!~"))
        {
            return null;
        }

        negate ^= scalar.Current[0] == '!';
        scalar.Advance();
        var pattern = scalar.Operand(embedded);
        const string expression = "~";
        var match = prefix
            ? SqlExpression<T>.BindScalar("STARTS_WITH", [left, pattern])
            : SqlExpression<T>.BindScalar("REGEXP_FULL_MATCH", [SqlCollatedCall.Reject(expression, left), SqlCollatedCall.Reject(expression, pattern)]);
        return row => (bool?)match(row) ^ negate;
    }

    /// <summary>Parses an ordinary binary comparison.</summary>
    /// <param name="left">Left operand.</param>
    /// <returns>The comparison.</returns>
    /// <exception cref="FormatException">Unknown operator.</exception>
    private Func<T, bool?> Binary(Func<T, object?> left)
    {
        if (SqlGrammar.PredicateEnds.Contains(scalar.Current))
        {
            return row => (bool?)left(row);
        }

        if (!SqlGrammar.Operators.TryGetValue(scalar.Current, out var operation))
        {
            throw new FormatException("Expected comparison operator.");
        }

        scalar.Advance();
        var all = Take("ALL");
        if (all || Take("ANY") || Take("SOME"))
        {
            Require("(");
            if (!scalar.Current.StartsWith('@'))
            {
                throw new FormatException("Expected a subquery after a comparison quantifier.");
            }

            var values = scalar.Operand(embedded);
            Require(")");
            var policy = SqlCollatedReader<T>.Resolve(left, values);
            return row => ((SqlMembership)values(row)!).Test(left(row), operation, all, policy.Current);
        }

        var right = scalar.Operand(embedded);
        var comparison = SqlCollatedReader<T>.Compare(left, right, compare);
        return row =>
        {
            var first = left(row);
            var second = right(row);
            return first is null || second is null ? null : operation(comparison(first, second));
        };
    }

    /// <summary>Checks the current token.</summary>
    /// <param name="expected">Keyword or punctuation.</param>
    /// <returns>Whether the token matches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool Is(string expected) => scalar.Current.Equals(expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>Consumes the current token if it matches.</summary>
    /// <param name="expected">Expected token.</param>
    /// <returns>Whether the token was consumed.</returns>
    private bool Take(string expected)
    {
        if (!Is(expected))
        {
            return false;
        }

        scalar.Advance();
        return true;
    }

    /// <summary>Consumes a mandatory token.</summary>
    /// <param name="expected">Expected token.</param>
    /// <exception cref="FormatException">Unexpected token.</exception>
    private void Require(string expected)
    {
        if (!Take(expected))
        {
            throw new FormatException($"Expected '{expected}', found '{SqlQuotedNames.Decode(scalar.Current)}'.");
        }
    }
}

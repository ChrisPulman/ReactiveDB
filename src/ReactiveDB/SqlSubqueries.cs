// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Typed subquery results for one enumeration of one SQL scope.</summary>
internal sealed class SqlSubqueries
{
    /// <summary>Existence predicate.</summary>
    private const string Exists = "EXISTS";

    /// <summary>Skips quoted text and set operands while locating query expressions.</summary>
    private static readonly Regex Expressions = new(
        @"'(?:[^']|'')*'|\b(?:UNION|INTERSECT|EXCEPT)(?:\s+ALL)?(?:\s+BY\s+NAME)?\s*\(|"
        + @"(?:(?:(?<op><>|!=|>=|<=|[<>=])\s*(?<mode>ANY|ALL|SOME)|(?<mode>\b(?:IN|EXISTS)))\s*)?(?<open>\()\s*(?:SELECT|VALUES|WITH)\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Operands private to the outer expression binder.</summary>
    private readonly List<Slot> _slots = [];

    /// <summary>Original expression labels by rewritten fragment.</summary>
    private readonly Dictionary<string, string> _labels = [];

    /// <summary>Finds an expression preceding the first derived input.</summary>
    /// <param name="text">Query block.</param>
    /// <param name="source">First derived input or minus one.</param>
    /// <returns>Next expression, if any.</returns>
    internal static Match? Find(string text, int source)
    {
        for (var match = Expressions.Match(text); match.Success; match = match.NextMatch())
        {
            var open = match.Groups["open"];
            if (open.Success && open.Index > 0 && (source < 0 || open.Index < source))
            {
                return match;
            }
        }

        return null;
    }

    /// <summary>Replaces a nested query with a hidden operand.</summary>
    /// <param name="text">Enclosing query.</param>
    /// <param name="expression">Nested expression.</param>
    /// <param name="close">Closing parenthesis.</param>
    /// <param name="input">Bound query.</param>
    /// <returns>Rewritten text.</returns>
    /// <exception cref="FormatException">Invalid projection width.</exception>
    internal string Add(string text, Match expression, int close, SqlResult input)
    {
        var mode = expression.Groups["mode"].Value.ToUpperInvariant();
        if (mode != Exists && input.Names.Length != 1)
        {
            throw new FormatException("A subquery operand must project one column.");
        }

        var single = mode is "" or Exists;
        var index = _slots.Count;
        var prefix = single ? '$' : '@';
        var name = $"{prefix}{index}$";
        while (text.Contains(name, StringComparison.Ordinal))
        {
            index++;
            name = $"{prefix}{index}$";
        }

        var op = expression.Groups["op"].Value;
        var indexed = mode == "IN" || (mode == "ALL" ? op is "<>" or "!=" : op == "=");
        _slots.Add(new(name, mode, input, indexed));
        var replacement = single ? name : $"{op}{mode} ({name})";
        _labels.Add(replacement, text[expression.Index..(close + 1)]);
        return string.Concat(text.AsSpan(0, expression.Index), replacement, text.AsSpan(close + 1));
    }

    /// <summary>Registers operands after wildcard expansion.</summary>
    /// <typeparam name="T">Outer row type.</typeparam>
    /// <param name="columns">Expression bindings.</param>
    internal void Map<T>(Dictionary<string, Func<T, object?>> columns)
    {
        foreach (var slot in _slots)
        {
            columns[slot.Name] = _ => slot.Value;
        }
    }

    /// <summary>Restores original labels for expressions without an explicit alias.</summary>
    /// <param name="outer">Bound parent query.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Public result schema and stream.</returns>
    /// <exception cref="FormatException">Duplicate output name.</exception>
    internal SqlResult Wrap(SqlResult outer, CancellationToken token)
    {
        var rows = Execute(outer.Rows, token);
        if (!Array.Exists(outer.Names, static name => name.Contains('$')))
        {
            return new(outer.Names, rows);
        }

        var names = (string[])outer.Names.Clone();
        for (var index = 0; index < names.Length; index++)
        {
            foreach (var pair in _labels)
            {
                names[index] = names[index].Replace(pair.Key, pair.Value, StringComparison.Ordinal);
            }
        }

        if (new HashSet<string>(names, StringComparer.OrdinalIgnoreCase).Count != names.Length)
        {
            throw new FormatException("Duplicate subquery projection.");
        }

        return new(names, SqlSet.Remap(rows, names, outer.Names, token));
    }

    /// <summary>Resolves operands before scanning the parent.</summary>
    /// <param name="rows">Parent query.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Projected results.</returns>
    private async IAsyncEnumerable<Row> Execute(IAsyncEnumerable<Row> rows, [EnumeratorCancellation] CancellationToken token)
    {
        foreach (var slot in _slots)
        {
            slot.Value = await slot.ReadAsync(token).ConfigureAwait(false);
        }

        await foreach (var row in rows.WithCancellation(token).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>One asynchronous input and its result.</summary>
    /// <param name="name">Hidden operand.</param>
    /// <param name="mode">Comparison kind.</param>
    /// <param name="input">Bound inner query.</param>
    /// <param name="indexed">Whether membership needs all distinct keys.</param>
    private sealed class Slot(string name, string mode, SqlResult input, bool indexed)
    {
        /// <summary>Gets the hidden operand.</summary>
        internal string Name => name;

        /// <summary>Gets or sets the result.</summary>
        internal object? Value { get; set; }

        /// <summary>Reads only the rows needed by the comparison.</summary>
        /// <param name="token">Query cancellation.</param>
        /// <returns>Scalar, truth value or collection.</returns>
        internal async ValueTask<object?> ReadAsync(CancellationToken token)
        {
            if (mode == Exists)
            {
                return SqlComparison.Box(await input.Rows.AnyAsync(token).ConfigureAwait(false));
            }

            var key = input.Names[0];
            if (mode.Length == 0)
            {
                var row = await input.Rows.SingleOrDefaultAsync(token).ConfigureAwait(false);
                return row?[key];
            }

            var set = new SqlMembership(indexed);
            await using var cursor = input.Rows.GetAsyncEnumerator(token);
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                set.Add(cursor.Current[key]);
            }

            return set;
        }
    }
}

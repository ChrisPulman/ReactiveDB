// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Maps one pivot expression to an ordered domain of category labels.</summary>
internal sealed class SqlPivotAxis
{
    /// <summary>Diagnostic of two equal categories.</summary>
    private const string Repeated = "Repeated PIVOT category.";

    /// <summary>Null-safe numeric index.</summary>
    private static readonly SqlJoinKeys Comparer = new([], true);

    /// <summary>Constant category, including signed numbers.</summary>
    private static readonly Regex Literal = new(
        @"\A(?:'(?:[^']|'')*'|[-+]?\d+(?:\.\d+)?|NULL|TRUE|FALSE)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Value selector.</summary>
    private readonly Func<Row, object?> _read;

    /// <summary>Distinct values in declaration or discovery order.</summary>
    private readonly Dictionary<object, Category> _labels;

    /// <summary>Explicit values indexed again with the collation of an enclosing query.</summary>
    private Dictionary<object, Category>? _correlated;

    /// <summary>Initializes a new instance of the <see cref="SqlPivotAxis"/> class.</summary>
    /// <param name="term">Axis expression and optional explicit values.</param>
    /// <param name="columns">Input fields.</param>
    /// <param name="used">Fields consumed by the pivot.</param>
    /// <exception cref="FormatException">Invalid value list.</exception>
    internal SqlPivotAxis(string term, Dictionary<string, Func<Row, object?>> columns, HashSet<string> used)
    {
        var start = SqlGrammar.FindClause(term, "IN");
        Dynamic = start < 0;
        var expression = Dynamic ? term : term[..start].TrimEnd();
        _read = new SqlExpression<Row>(expression, columns) { Reference = name => used.Add(name) }.Bind();
        _labels = CreateLabels(_read);
        if (Dynamic)
        {
            return;
        }

        var list = term[(start + "IN".Length)..].Trim();
        if (!list.StartsWith('(') || SqlNesting.Close(list, 1) != list.Length - 1)
        {
            throw new FormatException("Expected a parenthesized pivot value list.");
        }

        foreach (var item in SqlGrammar.Split(list[1..^1]))
        {
            Add(item);
        }
    }

    /// <summary>Initializes a new instance of the <see cref="SqlPivotAxis"/> class. Creates an empty domain for one discovery scan.</summary>
    /// <param name="read">Bound category selector.</param>
    private SqlPivotAxis(Func<Row, object?> read)
    {
        _read = read;
        _labels = CreateLabels(read);
        Dynamic = true;
    }

    /// <summary>Gets a value indicating whether input rows supply the categories.</summary>
    internal bool Dynamic { get; }

    /// <summary>Shares immutable lists and isolates discovered labels between readers.</summary>
    /// <returns>Axis for a single enumeration.</returns>
    internal SqlPivotAxis ForScan() => Dynamic ? new(_read) : this;

    /// <summary>Reads one component and discovers previously unseen labels.</summary>
    /// <param name="row">Input row.</param>
    /// <param name="limits">Statement budget for the discovered domain.</param>
    /// <returns>Shared category token or null for an excluded row.</returns>
    internal Category? Read(Row row, SqlStatementLimits limits)
    {
        var value = _read(row);
        if (!Dynamic)
        {
            return Index().GetValueOrDefault(Comparer.Scalar(value)!);
        }

        if (value is null)
        {
            return null;
        }

        limits.CheckKey(_labels, value);
        ref var category = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_labels, value, out _);
        return category ??= new Category(SqlMath.Text(value)!);
    }

    /// <summary>Orders discovered values, preserving explicit declaration order.</summary>
    /// <returns>Category tokens.</returns>
    internal Category[] Categories()
    {
        Category[] items = [.. _labels.Values];
        if (Dynamic)
        {
            Array.Sort(items, static (left, right) => SqlComparison.Compare(left.Label, right.Label));
        }

        return items;
    }

    /// <summary>Builds a domain using the same text equality and hash policy for discovery and explicit lists.</summary>
    /// <param name="read">Bound axis.</param>
    /// <returns>Empty label index.</returns>
    private static Dictionary<object, Category> CreateLabels(Func<Row, object?> read)
    {
        var comparer = SqlCollatedReader<Row>.Of(read) is { IsDefined: true } policy ? new SqlJoinKeys([], true, [policy]) : Comparer;
#if NET11_0_OR_GREATER
        return [with(comparer)];
#else
        return new(comparer);
#endif
    }

    /// <summary>Selects the index of an explicit list. A collation of an enclosing query is known only after binding.</summary>
    /// <returns>Categories by value.</returns>
    /// <exception cref="FormatException">Two categories are equal under the collation.</exception>
    private Dictionary<object, Category> Index()
    {
        if (_correlated is not null || SqlCollatedReader<Row>.Of(_read).Deferred is null)
        {
            return _correlated ?? _labels;
        }

        var labels = CreateLabels(_read);
        foreach (var (value, category) in _labels)
        {
            if (!labels.TryAdd(value, category))
            {
                throw new FormatException(Repeated);
            }
        }

        _correlated = labels;
        return labels;
    }

    /// <summary>Reads an explicit category and its optional output alias.</summary>
    /// <param name="item">Value expression.</param>
    /// <exception cref="FormatException">Invalid or duplicate category.</exception>
    private void Add(string item)
    {
        var alias = SqlGrammar.ColumnAlias.Match(item);
        var literal = alias.Success ? alias.Groups["input"].Value : item;
        if (!Literal.IsMatch(literal))
        {
            throw new FormatException("Expected a constant PIVOT category.");
        }

        var value = SqlConstants.ConvertLiteral(literal);
        var fallback = value is null ? "NULL" : SqlMath.Text(value)!;
        var label = alias.Success ? SqlIdentifier.Decode(alias.Groups["output"].Value) : fallback;
        if (!_labels.TryAdd(Comparer.Scalar(value)!, new(label)))
        {
            throw new FormatException(Repeated);
        }
    }

    /// <summary>Interned column identity shared by every group.</summary>
    /// <param name="label">Output label.</param>
    internal sealed class Category(string label)
    {
        /// <summary>Gets the display name.</summary>
        internal string Label => label;

        /// <summary>Gets the unique lookup key for a single-axis pivot.</summary>
        internal object?[] Key { get; } = [label];
    }
}

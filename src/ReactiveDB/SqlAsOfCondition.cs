// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Pair = ReactiveDB.SqlJoinPair;

namespace ReactiveDB;

/// <summary>Separates ASOF equality partitions from one directed order comparison.</summary>
/// <param name="schema">Visible join inputs.</param>
internal sealed class SqlAsOfCondition(SqlJoinSchema schema) : IEqualityComparer<Pair>
{
    /// <summary>Equality partitions evaluated without allocating composite keys.</summary>
    private readonly List<(Func<Pair, object?> Read, bool Safe, SqlCollation? Policy)> _partitions = [];

    /// <summary>Order expression for a single input.</summary>
    private Func<Pair, object?>? _order;

    /// <summary>Side observed while binding the current scalar.</summary>
    private bool? _right;

    /// <summary>Gets the inequality normalized to target-first order.</summary>
    internal AsOfMatch Match { get; private set; }

    /// <summary>Gets the comparison bound to the order operands.</summary>
    internal IComparer<object?> Order { get; private set; } = null!;

    /// <inheritdoc/>
    public bool Equals(Pair x, Pair y)
    {
        foreach (var (read, _, policy) in _partitions)
        {
            if (!SqlJoinKeys.Equal(read(x), read(y), policy))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public int GetHashCode(Pair obj)
    {
        HashCode hash = default;
        foreach (var (read, _, policy) in _partitions)
        {
            hash.Add(SqlJoinKeys.Hash(read(obj), policy));
        }

        return hash.ToHashCode();
    }

    /// <summary>Validates named keys or an explicit conjunction.</summary>
    /// <param name="shared">USING columns, with the final one ordered.</param>
    /// <param name="condition">ON condition.</param>
    /// <param name="outer">Enclosing row bindings.</param>
    /// <exception cref="FormatException">Missing comparison or unsupported condition, quoting the ON text.</exception>
    internal void Bind(string[] shared, string condition, SqlCorrelation? outer)
    {
        if (shared.Length != 0)
        {
            foreach (var name in shared)
            {
                if (name == shared[^1])
                {
                    _order = schema.Scope[name];
                    Order = Comparer<object?>.Create(SqlCollatedReader<Pair>.Compare(_order, _order, SqlComparison.Values));
                }
                else
                {
                    _partitions.Add((schema.Scope[name], false, SqlCollatedReader<Pair>.Policy(schema.Scope[name])));
                }
            }

            return;
        }

        try
        {
            Bind(condition, outer);
        }
        catch (FormatException error)
        {
            throw new FormatException($"Invalid ASOF condition '{condition}': {error.Message}", error);
        }
    }

    /// <summary>Excludes ordinary null partitions by returning a missing order value.</summary>
    /// <param name="row">One populated side of the join.</param>
    /// <returns>Partition and order value.</returns>
    internal (Pair Partition, object? Order) Key(Pair row)
    {
        foreach (var (read, safe, policy) in _partitions)
        {
            if (SqlJoinKeys.Validate(read(row), policy) is null && !safe)
            {
                return (row, null);
            }
        }

        return (row, _order!(row));
    }

    /// <summary>Parses the comparison operator, including null-safe equality.</summary>
    /// <param name="cursor">Scalar cursor.</param>
    /// <returns>Operator token.</returns>
    private static string Operator(SqlExpression<Pair> cursor)
    {
        var symbol = cursor.Current.ToUpperInvariant();
        cursor.Advance();
        if (symbol == "IS")
        {
            Require(cursor, "NOT");
            Require(cursor, "DISTINCT");
            Require(cursor, "FROM");
        }

        return symbol;
    }

    /// <summary>Consumes a required grammar token.</summary>
    /// <param name="cursor">Current input.</param>
    /// <param name="expected">Expected token.</param>
    /// <exception cref="FormatException">Unexpected token.</exception>
    private static void Require(SqlExpression<Pair> cursor, string expected)
    {
        if (!cursor.Current.Equals(expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException($"Expected '{expected}' in comparison.");
        }

        cursor.Advance();
    }

    /// <summary>Normalizes the inequality for lookup.</summary>
    /// <param name="symbol">Comparison operator.</param>
    /// <param name="reversed">Whether the right input was written first.</param>
    /// <returns>Search direction.</returns>
    /// <exception cref="FormatException">Unsupported comparison.</exception>
    private static AsOfMatch Direction(string symbol, bool reversed) => (symbol, reversed) switch
    {
        (">=", false) or ("<=", true) => AsOfMatch.AtOrBefore,
        (">", false) or ("<", true) => AsOfMatch.Before,
        ("<=", false) or (">=", true) => AsOfMatch.AtOrAfter,
        ("<", false) or (">", true) => AsOfMatch.After,
        _ => throw new FormatException($"Unsupported operator '{symbol}'; use =, IS NOT DISTINCT FROM or one of >=, >, <=, <."),
    };

    /// <summary>Parses an explicit ON conjunction.</summary>
    /// <param name="condition">ON condition.</param>
    /// <param name="outer">Enclosing row bindings.</param>
    /// <exception cref="FormatException">Residual tokens or no ordering comparison.</exception>
    private void Bind(string condition, SqlCorrelation? outer)
    {
        var cursor = new SqlExpression<Pair>(condition, schema.Scope, true) { Reference = Track, Outer = outer };
        cursor.Advance();
        Conjunction(cursor);
        if (cursor.Current.Length != 0)
        {
            throw new FormatException($"Unsupported predicate at '{cursor.Current}'; combine comparisons with AND.");
        }

        if (_order is null)
        {
            throw new FormatException("Expected one ordering comparison (>=, >, <=, or <).");
        }
    }

    /// <summary>Checks that each scalar is evaluable against one input alone.</summary>
    /// <param name="name">Bound column.</param>
    /// <exception cref="FormatException">The operand crosses inputs.</exception>
    private void Track(string name)
    {
        var right = schema.Right(name);
        if (_right is { } side && side != right)
        {
            throw new FormatException("An operand cannot combine both sides of the join.");
        }

        _right = right;
    }

    /// <summary>Reads comparisons and nested groups with the scalar expression depth limit.</summary>
    /// <param name="cursor">Input tokens.</param>
    private void Conjunction(SqlExpression<Pair> cursor)
    {
        while (true)
        {
            cursor.ConsumeTerm();
            if (cursor.Current == "(" && cursor.IsGroup())
            {
                cursor.Advance();
                Conjunction(cursor);
                Require(cursor, ")");
            }
            else
            {
                Comparison(cursor);
            }

            if (!cursor.Current.Equals("AND", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            cursor.Advance();
        }
    }

    /// <summary>Captures the side referenced by one scalar.</summary>
    /// <param name="cursor">Scalar cursor.</param>
    /// <returns>Accessor and source side.</returns>
    /// <exception cref="FormatException">Missing input reference.</exception>
    private (Func<Pair, object?> Read, bool Right) Operand(SqlExpression<Pair> cursor)
    {
        _right = null;
        var read = cursor.Operand(true);
        return (read, Side());
    }

    /// <summary>Gets the side discovered by the scalar binder.</summary>
    /// <returns>Whether the input belongs to the right.</returns>
    /// <exception cref="FormatException">Missing input reference.</exception>
    private bool Side() => _right ?? throw new FormatException("Operands must reference an input column.");

    /// <summary>Binds operands and records their normalized inequality or partition selector.</summary>
    /// <param name="cursor">Current expression.</param>
    /// <exception cref="FormatException">Both sides are required and only one order test is allowed.</exception>
    private void Comparison(SqlExpression<Pair> cursor)
    {
        var (first, reversed) = Operand(cursor);
        var symbol = Operator(cursor);
        var (second, other) = Operand(cursor);
        if (reversed == other)
        {
            throw new FormatException("Comparisons must use columns from opposite inputs.");
        }

        var left = reversed ? second : first;
        var right = reversed ? first : second;
        object? Read(Pair pair) => pair.Left is null ? right(pair) : left(pair);
        if (symbol is "=" or "IS")
        {
            var firstPolicy = SqlCollatedReader<Pair>.Policy(first);
            var secondPolicy = SqlCollatedReader<Pair>.Policy(second);
            var policy = firstPolicy is null && secondPolicy is null ? null : SqlCollation.Resolve(firstPolicy, secondPolicy);
            _partitions.Add((Read, symbol == "IS", policy));
            return;
        }

        var match = Direction(symbol, reversed);
        if (_order is not null)
        {
            throw new FormatException("Only one ordering comparison is allowed.");
        }

        Order = Comparer<object?>.Create(SqlCollatedReader<Pair>.Compare(first, second, SqlComparison.Values));
        Match = match;
        _order = Read;
    }
}

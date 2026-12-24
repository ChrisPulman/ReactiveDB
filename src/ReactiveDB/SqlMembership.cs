// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Summarizes one input for three-valued membership and quantified comparisons.</summary>
/// <param name="indexed">Keep every distinct key when the endpoints cannot decide a match.</param>
internal sealed class SqlMembership(bool indexed)
{
    /// <summary>Limit captured when building the membership index.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>All non-null keys for equality searches.</summary>
    private readonly HashSet<object>? _keys = indexed ? new HashSet<object>(new SqlJoinKeys([], false)) : null;

    /// <summary>Whether any row has a missing value.</summary>
    private bool _hasNull;

    /// <summary>Lowest non-null value for range comparisons.</summary>
    private object? _minimum;

    /// <summary>Highest non-null value for range comparisons.</summary>
    private object? _maximum;

    /// <summary>Adds a projected value.</summary>
    /// <param name="value">Right operand.</param>
    internal void Add(object? value)
    {
        if (value is null)
        {
            _hasNull = true;
            return;
        }

        if (_keys is not null)
        {
            _ = _limits.Retain(_keys, value);
            return;
        }

        if (_minimum is null || SqlComparison.Compare(value, _minimum) < 0)
        {
            _minimum = value;
        }

        if (_maximum is null || SqlComparison.Compare(value, _maximum) > 0)
        {
            _maximum = value;
        }
    }

    /// <summary>Handles equality with ANY and inequality with ALL by probing a shared key index.</summary>
    /// <param name="value">Left operand.</param>
    /// <returns>SQL membership truth value.</returns>
    internal bool? Contains(object? value)
    {
        if (value is null)
        {
            return _hasNull || _keys!.Count > 0 ? null : false;
        }

        if (_keys!.Contains(value))
        {
            return true;
        }

        return _hasNull ? null : false;
    }

    /// <summary>Checks the two extrema for monotone comparisons, equality with ALL and inequality with ANY.</summary>
    /// <param name="value">Left operand.</param>
    /// <param name="operation">Comparison operator.</param>
    /// <param name="all">Require every comparison to hold.</param>
    /// <returns>SQL truth value.</returns>
    internal bool? Test(object? value, Func<int, bool> operation, bool all)
    {
        if (_keys is not null)
        {
            return Contains(value) ^ all;
        }

        if (_minimum is null)
        {
            return _hasNull ? null : all;
        }

        if (value is null)
        {
            return null;
        }

        if (operation(SqlComparison.Compare(value, _minimum)) != all || operation(SqlComparison.Compare(value, _maximum)) != all)
        {
            return !all;
        }

        return _hasNull ? null : all;
    }
}

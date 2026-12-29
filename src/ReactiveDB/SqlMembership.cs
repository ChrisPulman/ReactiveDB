// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Summarizes one input for three-valued membership and quantified comparisons.</summary>
/// <param name="indexed">Keep every distinct key when the endpoints cannot decide a match.</param>
/// <param name="policy">Locale collation of the subquery column, or null.</param>
internal sealed class SqlMembership(bool indexed, SqlCollation? policy = null) : IDisposable
{
    /// <summary>Limit captured when building the membership index.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>All non-null keys for equality searches.</summary>
    private readonly HashSet<object>? _keys = indexed ? new HashSet<object>(new SqlJoinKeys([], false, [policy])) : null;

    /// <summary>Value order of the endpoints.</summary>
    private readonly Comparison<object?> _compare = policy is null ? SqlComparison.Compare : new SqlOrder(string.Empty, false, false, policy).Compare;

    /// <summary>Bytes reserved for the primary index.</summary>
    private long _bytes;

    /// <summary>Bytes reserved for the secondary index.</summary>
    private long _collatedBytes;

    /// <summary>Keys indexed again for the left operand's locale collation.</summary>
    private (string Name, HashSet<object> Keys)? _collated;

    /// <summary>Whether any row has a missing value.</summary>
    private bool _hasNull;

    /// <summary>Lowest non-null value for range comparisons.</summary>
    private object? _minimum;

    /// <summary>Highest non-null value for range comparisons.</summary>
    private object? _maximum;

    /// <inheritdoc/>
    public void Dispose()
    {
        SqlStatementLimits.Resources?.Release(_bytes + _collatedBytes);
        _bytes = 0;
        _collatedBytes = 0;
        _keys?.Clear();
        _collated = null;
        _minimum = null;
        _maximum = null;
    }

    /// <summary>Reads the membership column while the statement owns the retained keys.</summary>
    /// <param name="rows">Subquery rows.</param>
    /// <param name="key">Projected name.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Completion of the scan.</returns>
    internal async ValueTask ReadAsync(IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows, string key, CancellationToken token)
    {
        var cursor = rows.GetAsyncEnumerator(token);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                Add(cursor.Current[key]);
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
    }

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
            if (SqlStatementLimits.Resources is null)
            {
                _ = _limits.Retain(_keys, value);
                return;
            }

            if (!_keys.Contains(value))
            {
                _limits.CheckBuffer(_keys.Count + 1L);
                _bytes += SqlRetainedInput.Charge(value);
                _ = _keys.Add(value);
            }

            return;
        }

        if (_minimum is null || _compare(value, _minimum) < 0)
        {
            _minimum = value;
        }

        if (_maximum is null || _compare(value, _maximum) > 0)
        {
            _maximum = value;
        }
    }

    /// <summary>Handles equality with ANY and inequality with ALL by probing a shared key index.</summary>
    /// <param name="value">Left operand.</param>
    /// <param name="collation">Explicit collation of the left operand, or null.</param>
    /// <returns>SQL membership truth value.</returns>
    internal bool? Contains(object? value, SqlCollation? collation = null)
    {
        if (value is null)
        {
            return _hasNull || _keys!.Count > 0 ? null : false;
        }

        if (Index(collation).Contains(value))
        {
            return true;
        }

        return _hasNull ? null : false;
    }

    /// <summary>Checks the two extrema for monotone comparisons, equality with ALL and inequality with ANY.</summary>
    /// <param name="value">Left operand.</param>
    /// <param name="operation">Comparison operator.</param>
    /// <param name="all">Require every comparison to hold.</param>
    /// <param name="collation">Explicit collation of the left operand, or null.</param>
    /// <returns>SQL truth value.</returns>
    /// <exception cref="FormatException">Only the left operand of a range comparison has a locale collation.</exception>
    internal bool? Test(object? value, Func<int, bool> operation, bool all, SqlCollation? collation = null)
    {
        if (_keys is not null)
        {
            return Contains(value, collation) ^ all;
        }

        if (Bind(collation) is not null && policy is null)
        {
            // The endpoints were selected before the left operand's order was known.
            throw new FormatException("A quantified range comparison needs its locale collation on the subquery column.");
        }

        if (_minimum is null)
        {
            return _hasNull ? null : all;
        }

        if (value is null)
        {
            return null;
        }

        if (operation(_compare(value, _minimum)) != all || operation(_compare(value, _maximum)) != all)
        {
            return !all;
        }

        return _hasNull ? null : all;
    }

    /// <summary>Resolves the locale collation of the comparison.</summary>
    /// <param name="collation">Explicit collation of the left operand.</param>
    /// <returns>Locale collation, or null for the default comparison.</returns>
    private SqlCollation? Bind(SqlCollation? collation) =>
        policy is not null || collation is { IsLocale: true } ? SqlCollation.Resolve(collation, policy) : null;

    /// <summary>Selects the key index that matches the comparison.</summary>
    /// <param name="collation">Explicit collation of the left operand.</param>
    /// <returns>Distinct keys.</returns>
    private HashSet<object> Index(SqlCollation? collation)
    {
        if (Bind(collation) is not { } bound || policy is not null)
        {
            return _keys!;
        }

        if (_collated is not { } current || current.Name != bound.Name)
        {
            SqlStatementLimits.Resources?.Release(_collatedBytes);
            _collatedBytes = 0;
            _collated = null;
#if NET11_0_OR_GREATER
            current = (bound.Name, [with(new SqlJoinKeys([], false, [bound]))]);
#else
            current = (bound.Name, new(new SqlJoinKeys([], false, [bound])));
#endif
            foreach (var key in _keys!)
            {
                if (current.Keys.Contains(key))
                {
                    continue;
                }

                _collatedBytes += SqlRetainedInput.Charge(key);
                _ = current.Keys.Add(key);
            }

            _collated = current;
        }

        return current.Keys;
    }
}

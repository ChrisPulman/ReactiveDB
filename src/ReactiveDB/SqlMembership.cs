// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Summarizes one input for three-valued membership and quantified comparisons.</summary>
/// <param name="indexed">Keep every distinct key when the endpoints cannot decide a match.</param>
/// <param name="policy">Collation of the subquery column, or null.</param>
internal sealed class SqlMembership(bool indexed, SqlCollation? policy = null) : IDisposable
{
    /// <summary>Limit captured when building the membership index.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>All non-null keys for equality searches.</summary>
    private readonly HashSet<object>? _keys = indexed ? new HashSet<object>(new SqlJoinKeys([], false, policy is null ? null : [new(policy)])) : null;

    /// <summary>Value order of the endpoints.</summary>
    private readonly Comparison<object?> _compare = policy is null ? SqlComparison.Compare : new SqlOrder(string.Empty, false, false, new(policy)).Compare;

    /// <summary>Bytes reserved for the primary index.</summary>
    private long _bytes;

    /// <summary>Bytes reserved for the secondary index.</summary>
    private long _collatedBytes;

    /// <summary>Keys indexed again for the left operand's collation.</summary>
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
    /// <param name="collation">Collation of the comparison, or null.</param>
    /// <returns>SQL membership truth value.</returns>
    internal bool? Contains(object? value, SqlCollation? collation = null)
    {
        if (value is null)
        {
            return _hasNull || _keys!.Count > 0 ? null : false;
        }

        if (Index(collation).Contains(SqlJoinKeys.Validate(value, collation)!))
        {
            return true;
        }

        return _hasNull ? null : false;
    }

    /// <summary>Checks the two extrema for monotone comparisons, equality with ALL and inequality with ANY.</summary>
    /// <param name="value">Left operand.</param>
    /// <param name="operation">Comparison operator.</param>
    /// <param name="all">Require every comparison to hold.</param>
    /// <param name="collation">Collation of the comparison, or null.</param>
    /// <returns>SQL truth value.</returns>
    /// <exception cref="FormatException">Only the left operand of a range comparison has a collation.</exception>
    internal bool? Test(object? value, Func<int, bool> operation, bool all, SqlCollation? collation = null)
    {
        if (_keys is not null)
        {
            return Contains(value, collation) ^ all;
        }

        CheckEndpoints(collation);
        if (_minimum is null)
        {
            return _hasNull ? null : all;
        }

        if (value is null)
        {
            return null;
        }

        _ = SqlJoinKeys.Validate(value, collation);
        if (operation(_compare(value, _minimum)) != all || operation(_compare(value, _maximum)) != all)
        {
            return !all;
        }

        return _hasNull ? null : all;
    }

    /// <summary>Requires endpoints selected with the order of the comparison.</summary>
    /// <param name="collation">Collation of the comparison, or null.</param>
    /// <exception cref="FormatException">Only the left operand has a collation.</exception>
    private void CheckEndpoints(SqlCollation? collation)
    {
        if (policy is null && collation is not null && !ReferenceEquals(collation, SqlCollation.Binary))
        {
            throw new FormatException("A quantified range comparison needs its collation on the subquery column.");
        }
    }

    /// <summary>Selects the key index that matches the comparison.</summary>
    /// <param name="collation">Collation of the comparison, or null.</param>
    /// <returns>Distinct keys.</returns>
    private HashSet<object> Index(SqlCollation? collation)
    {
        if (collation is null || policy is not null)
        {
            return _keys!;
        }

        if (_collated is not { } current || current.Name != collation.Name)
        {
            SqlStatementLimits.Resources?.Release(_collatedBytes);
            _collatedBytes = 0;
            _collated = null;
#if NET11_0_OR_GREATER
            current = (collation.Name, [with(new SqlJoinKeys([], false, [new(collation)]))]);
#else
            current = (collation.Name, new(new SqlJoinKeys([], false, [new(collation)])));
#endif
            foreach (var key in _keys!)
            {
                if (current.Keys.Contains(SqlJoinKeys.Validate(key, collation)!))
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

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds direct stored columns for vectorized ordering.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Ordering keys following the primary scan key.</summary>
    private SqlVectorizedSortKey[] _secondary = [];

    /// <summary>Whether ordering retains the entire result.</summary>
    private bool _fullSort;

    /// <summary>Whether the page includes rows tied at its boundary.</summary>
    private bool _withTies;

    /// <summary>Binds the requested ordering keys and page policy.</summary>
    /// <typeparam name="T">Mapped row type.</typeparam>
    /// <param name="terms">Nonempty ordering terms.</param>
    /// <param name="mapping">Direct column selectors.</param>
    /// <param name="fullSort">Whether to retain all ordered rows.</param>
    /// <param name="withTies">Whether to include boundary ties.</param>
    /// <returns>Whether every ordering key supports typed batches.</returns>
    internal bool BindOrder<T>(SqlOrder[] terms, Dictionary<string, Func<T, object?>> mapping, bool fullSort, bool withTies)
    {
        if (!mapping.TryGetValue(terms[0].Name, out var primary) || !Order(terms[0], primary))
        {
            return false;
        }

        var secondary = terms.Length == 1 ? [] : new SqlVectorizedSortKey[terms.Length - 1];
        for (var index = 1; index < terms.Length; index++)
        {
            if (!mapping.TryGetValue(terms[index].Name, out var reader) || !TrySortKey(terms[index], reader, out secondary[index - 1]))
            {
                return false;
            }
        }

        _secondary = secondary;
        _fullSort = fullSort;
        _withTies = withTies;
        return true;
    }

    /// <summary>Resolves an additional key on demand for primary peers.</summary>
    /// <param name="order">Requested term.</param>
    /// <param name="reader">Source selector.</param>
    /// <param name="key">Bound key.</param>
    /// <returns>Whether the column supports typed ordering.</returns>
    private bool TrySortKey(SqlOrder order, object reader, out SqlVectorizedSortKey key)
    {
        if (order.Collation is null && Storage(reader, false, true, out var offset) is { } kind)
        {
            key = new(offset, kind, order);
            return true;
        }

        key = default;
        return false;
    }
}

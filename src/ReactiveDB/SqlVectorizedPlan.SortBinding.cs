// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds direct stored columns for vectorized ordering.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Computed primary calculation index, or minus one for a stored key.</summary>
    private int _orderStep = -1;

    /// <summary>Ordering keys following the primary scan key.</summary>
    private SqlVectorizedSortKey[] _secondary = [];

    /// <summary>Calculation slots for computed secondary keys in term order.</summary>
    private int[] _secondarySteps = [];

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
    /// <param name="names">Visible result labels in output order.</param>
    /// <returns>Whether every ordering key supports typed batches.</returns>
    internal bool BindOrder<T>(SqlOrder[] terms, Dictionary<string, Func<T, object?>> mapping, bool fullSort, bool withTies, ReadOnlySpan<string> names = default)
    {
        if (!mapping.TryGetValue(terms[0].Name, out var primary) || !BindPrimary(terms[0], primary, names))
        {
            return false;
        }

        var secondary = terms.Length == 1 ? [] : new SqlVectorizedSortKey[terms.Length - 1];
        List<int>? secondarySteps = null;
        for (var index = 1; index < terms.Length; index++)
        {
            if (!mapping.TryGetValue(terms[index].Name, out var reader))
            {
                return false;
            }

            if (TrySortKey(terms[index], reader, out secondary[index - 1]))
            {
                continue;
            }

            var step = BindComputedOrder(terms[index], reader, names);
            if (step < 0)
            {
                return false;
            }

            secondarySteps ??= [];
            secondary[index - 1] = new(~secondarySteps.Count, _steps![step].Kind!.Value, terms[index]);
            secondarySteps.Add(step);
        }

        _secondarySteps = secondarySteps is null ? [] : [.. secondarySteps];
        _secondary = secondary;
        _fullSort = fullSort;
        _withTies = withTies;
        return true;
    }

    /// <summary>Binds a stored key or a supported numeric calculation.</summary>
    /// <typeparam name="T">Mapped row type.</typeparam>
    /// <param name="order">Primary ordering policy.</param>
    /// <param name="reader">Mapped expression reader.</param>
    /// <param name="names">Visible output labels.</param>
    /// <returns>Whether the key supports typed batch evaluation.</returns>
    private bool BindPrimary<T>(SqlOrder order, Func<T, object?> reader, ReadOnlySpan<string> names)
    {
        if (Order(order, reader))
        {
            _orderStep = -1;
            return true;
        }

        _scanOrder = order;
        _orderStep = BindComputedOrder(order, reader, names);
        return _orderStep >= 0;
    }

    /// <summary>Binds numeric arithmetic at any position in the ordering.</summary>
    /// <typeparam name="T">Mapped row type.</typeparam>
    /// <param name="order">Requested ordering term.</param>
    /// <param name="reader">Resolved expression.</param>
    /// <param name="names">Visible output labels.</param>
    /// <returns>Computed slot or minus one for scalar fallback.</returns>
    private int BindComputedOrder<T>(SqlOrder order, Func<T, object?> reader, ReadOnlySpan<string> names) =>
        order.Collation is null && reader.Target is SqlBinaryReader<T> expression
            ? BindOrderStep(order.Name, names, expression)
            : -1;

    /// <summary>Reuses a projected calculation or compiles an unprojected order term.</summary>
    /// <typeparam name="T">Mapped row type.</typeparam>
    /// <param name="name">Ordering alias or expression.</param>
    /// <param name="names">Visible output labels.</param>
    /// <param name="expression">Resolved arithmetic.</param>
    /// <returns>Calculation slot or a negative value for unsupported arithmetic.</returns>
    private int BindOrderStep<T>(string name, ReadOnlySpan<string> names, SqlBinaryReader<T> expression)
    {
        for (var i = 0; i < names.Length; i++)
        {
            if (names[i].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return _outputs![i] - 1;
            }
        }

        _steps ??= [];
        return BindCalculation(expression, 0);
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

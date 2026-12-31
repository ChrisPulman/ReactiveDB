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
        var written = AppendLowWord(_orderStep, terms[0], 0, ref secondary, ref secondarySteps);
        for (var index = 1; index < terms.Length; index++)
        {
            if (!mapping.TryGetValue(terms[index].Name, out var reader))
            {
                return false;
            }

            if (TrySortKey(terms[index], reader, out secondary[written]))
            {
                written++;
                continue;
            }

            var step = BindComputedOrder(terms[index], reader, names);
            if (step < 0)
            {
                return false;
            }

            secondarySteps ??= [];
            secondary[written] = new(~secondarySteps.Count, _steps![step].KeyKind, terms[index]);
            secondarySteps.Add(step);
            written = AppendLowWord(step, terms[index], written + 1, ref secondary, ref secondarySteps);
        }

        _secondarySteps = secondarySteps is null ? [] : [.. secondarySteps];
        _secondary = secondary;
        _fullSort = fullSort;
        _withTies = withTies;
        return true;
    }

    /// <summary>Keeps the trailing word adjacent to its signed leading key, ahead of later SQL terms.</summary>
    /// <param name="step">Computed instruction or minus one for a stored key.</param>
    /// <param name="order">Sort direction and null placement shared by both words.</param>
    /// <param name="written">Number of secondary terms already bound.</param>
    /// <param name="keys">Secondary terms in comparison order.</param>
    /// <param name="steps">Instructions whose values are retained for comparisons.</param>
    /// <returns>Next free secondary ordinal.</returns>
    private int AppendLowWord(int step, in SqlOrder order, int written, ref SqlVectorizedSortKey[] keys, ref List<int>? steps)
    {
        if (step < 0 || _steps![step].Fixed is not { Wide: true })
        {
            return written;
        }

        Array.Resize(ref keys, keys.Length + 1);
        steps ??= [];
        keys[written] = new(~steps.Count, SqlVectorizedKind.Int64, order);
        steps.Add(~step);
        return written + 1;
    }

    /// <summary>Binds a stored key or a supported numeric calculation.</summary>
    /// <typeparam name="T">Mapped row type.</typeparam>
    /// <param name="order">Primary ordering policy.</param>
    /// <param name="reader">Mapped expression reader.</param>
    /// <param name="names">Visible output labels.</param>
    /// <returns>Whether the key supports typed batch evaluation.</returns>
    private bool BindPrimary<T>(in SqlOrder order, Func<T, object?> reader, ReadOnlySpan<string> names)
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
    private int BindComputedOrder<T>(in SqlOrder order, Func<T, object?> reader, ReadOnlySpan<string> names) =>
        order.Collation is null ? BindNumericKey(order.Name, reader, names) : -1;

    /// <summary>Resolves arithmetic and its optional fixed-point declaration for sorting or duplicate elimination.</summary>
    /// <typeparam name="T">Mapped row type.</typeparam>
    /// <param name="name">Visible name or expression.</param>
    /// <param name="reader">Resolved key reader.</param>
    /// <param name="names">Visible output labels.</param>
    /// <returns>Computed instruction or minus one for a nonnumeric key.</returns>
    private int BindNumericKey<T>(string name, Func<T, object?> reader, ReadOnlySpan<string> names)
    {
        var declared = reader.Target as SqlDeclaredReader<T>;
        var expression = declared?.Arithmetic ?? reader.Target as SqlBinaryReader<T>;
        return expression is null ? -1 : BindOrderStep(name, names, expression, declared is not null);
    }

    /// <summary>Reuses a projected calculation or compiles an unprojected order term.</summary>
    /// <typeparam name="T">Mapped row type.</typeparam>
    /// <param name="name">Ordering alias or expression.</param>
    /// <param name="names">Visible output labels.</param>
    /// <param name="expression">Resolved arithmetic.</param>
    /// <param name="declared">Whether declaration binding preserved the evaluator.</param>
    /// <returns>Calculation slot or a negative value for unsupported arithmetic.</returns>
    private int BindOrderStep<T>(string name, ReadOnlySpan<string> names, SqlBinaryReader<T> expression, bool declared)
    {
        for (var i = 0; i < names.Length; i++)
        {
            if (names[i].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return _outputs![i] - 1;
            }
        }

        _steps ??= [];
        return BindCalculation(expression, 0, declared);
    }

    /// <summary>Resolves an additional key on demand for primary peers.</summary>
    /// <param name="order">Requested term.</param>
    /// <param name="reader">Source selector.</param>
    /// <param name="key">Bound key.</param>
    /// <returns>Whether the column supports typed ordering.</returns>
    private bool TrySortKey(in SqlOrder order, object reader, out SqlVectorizedSortKey key)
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

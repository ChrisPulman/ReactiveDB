// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compiles arithmetic operands of numeric batch predicates.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Whether a filter needs calculation buffers before selection.</summary>
    private bool _arithmeticFilter;

    /// <summary>Parses comparisons over stored or materialized slots.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="resolve">Operand lookup.</param>
    /// <returns>Bound predicate or null for unsupported syntax.</returns>
    private SqlVectorizedPredicate? ParsePredicate(string text, Func<string, int> resolve)
    {
        var predicate = SqlVectorizedPredicate.Parse(
            text,
            resolve,
            out var buffers,
            slot => _columns[slot].Kind == SqlVectorizedKind.Double,
            slot => _columns[slot].Kind == SqlVectorizedKind.Text,
            slot => _columns[slot].Kind == SqlVectorizedKind.Boolean,
            slot => _columns[slot].Kind);
        _buffers = Math.Max(_buffers, buffers);
        return predicate;
    }

    /// <summary>Reuses projection arithmetic for the operands of a complete predicate.</summary>
    /// <param name="text">Original SQL predicate.</param>
    /// <param name="lookup">Visible source bindings.</param>
    /// <param name="resolve">Stored column resolver.</param>
    /// <returns>Bound predicate with an overflow path, or null for row execution.</returns>
    private SqlVectorizedPredicate? ArithmeticPredicate(string text, Func<string, object?> lookup, Func<string, int> resolve)
    {
        if (text.AsSpan().IndexOfAny("+-*/%") < 0)
        {
            return null;
        }

        var columns = new Dictionary<string, Func<SqlRecord, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in _layout.Selectors.Keys)
        {
            if (lookup(name) is Func<SqlRecord, object?> read)
            {
                columns.Add(name, read);
            }
        }

        var inputs = new List<(int Step, int Slot)>();
        var slots = new Dictionary<string, int>(StringComparer.Ordinal);
        try
        {
            var rewritten = SqlPredicateArithmetic.Rewrite(text, part => BindOperand(part, columns, inputs, slots, text));
            if (rewritten is null || ParsePredicate(rewritten, name => slots.TryGetValue(name, out var slot) ? slot : resolve(name)) is not { } predicate)
            {
                return null;
            }

            var fallback = new SqlPredicate<SqlRecord>(new SqlExpression<SqlRecord>(text, columns, true), SqlComparison.Values, false).Bind();
            predicate.Arithmetic = new(inputs, fallback);
            _arithmeticFilter = true;
            return predicate;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Allocates one materialized slot per distinct arithmetic result in the filter.</summary>
    /// <param name="part">Arithmetic SQL operand.</param>
    /// <param name="columns">Scalar input bindings.</param>
    /// <param name="inputs">Computed slots.</param>
    /// <param name="slots">Synthetic names visible only inside this predicate.</param>
    /// <param name="text">Original predicate used to avoid identifier collisions.</param>
    /// <returns>Replacement operand or null when scalar execution is required.</returns>
    private string? BindOperand(
        string part,
        Dictionary<string, Func<SqlRecord, object?>> columns,
        List<(int Step, int Slot)> inputs,
        Dictionary<string, int> slots,
        string text)
    {
        var reader = new SqlExpression<SqlRecord>(part, columns, true).Bind();
        if (reader.Target is not SqlBinaryReader<SqlRecord> expression)
        {
            return null;
        }

        _steps ??= [];
        _reuseCalculations = true;
        var step = BindCalculation(expression, 0);
        if (step < 0)
        {
            return null;
        }

        var name = $"__rx_calc_{step}";
        while (text.Contains(name, StringComparison.OrdinalIgnoreCase))
        {
            name = $"_{name}";
        }

        if (!slots.ContainsKey(name))
        {
            var destination = AddSlot(-1, _steps[step].Kind!.Value);
            slots.Add(name, destination);
            inputs.Add((step, destination));
        }

        return $" {name} ";
    }
}

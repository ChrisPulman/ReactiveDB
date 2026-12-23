// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds computed reduction inputs to shared typed batch destinations.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Whether any group key or aggregate input uses arithmetic.</summary>
    private bool _computedReduction;

    /// <summary>Unfiltered calculation destinations shared across reductions and grouping keys.</summary>
    private List<(int Step, int Slot)>? _aggregateInputs;

    /// <summary>Resolves a supported arithmetic reader to a shared materialized input slot.</summary>
    /// <param name="reader">Bound source expression.</param>
    /// <param name="filter">Optional aggregate-local predicate.</param>
    /// <returns>The destination slot, or minus one for scalar fallback.</returns>
    private int ComputedSlot(object reader, LocalFilter? filter)
    {
        if (reader is not Func<SqlRecord, object?> { Target: SqlBinaryReader<SqlRecord> expression })
        {
            return -1;
        }

        _steps ??= [];
        _reuseCalculations = true;
        var step = BindCalculation(expression, 0);
        if (step < 0)
        {
            return -1;
        }

        _computedReduction = true;
        var inputs = filter is null ? _aggregateInputs ??= [] : filter.EnsureInputs();
        foreach (var input in inputs)
        {
            if (input.Step == step)
            {
                return input.Slot;
            }
        }

        var slot = AddSlot(-1, _steps[step].Kind!.Value);
        inputs.Add((step, slot));
        return slot;
    }
}

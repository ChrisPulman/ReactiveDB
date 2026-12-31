// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates grouped scalar statistics.</summary>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>State for one aggregate.</summary>
    private partial struct State
    {
        /// <summary>Accumulates an accepted scalar, sharing retained slots across groups.</summary>
        /// <param name="item">Bound operation.</param>
        /// <param name="value">Accepted input.</param>
        /// <param name="row">Input row.</param>
        /// <param name="compare">SQL comparator.</param>
        /// <param name="budget">Shared reduction counter.</param>
        private void AddAccepted(in Projection item, object? value, T row, Comparison<object?> compare, SqlReductionBudget? budget)
        {
            var operation = item.Operation;
            var mode = operation == ModeOperation;
            var modeBudget = item.Distinct ? null : budget;
            if (!mode)
            {
                budget?.ReserveValue(item.Distinct, item.Quantile, Count, value);
                modeBudget = null;
            }

            if (item.Terms is not null)
            {
                var ordered = (SqlOrderedValues<T>)(Selected ??= new SqlOrderedValues<T>(item.Terms, mode, SqlCollatedReader<T>.Policy(item.Read)));
                ordered.Add(row, value, item.CollectsOrder, operation == LastOperation, modeBudget);
            }
            else if (mode)
            {
                ((SqlMode)(Selected ??= new SqlMode(policy: SqlCollatedReader<T>.Policy(item.Read)))).Add(value!, modeBudget);
            }
            else if (item.IsDispersion)
            {
                ((SqlDispersion)(Selected ??= new SqlDispersion())).Add(value!, Count);
            }
            else
            {
                AddUnordered(item, value, compare);
            }
        }

        /// <summary>Accumulates numeric or order statistics.</summary>
        /// <param name="item">Projection.</param>
        /// <param name="value">Input.</param>
        /// <param name="compare">Comparator.</param>
        private void AddStatistic(in Projection item, object? value, Comparison<object?> compare)
        {
            if (item.Operation == SqlApproxDistinct.Name)
            {
                ((SqlApproxDistinct)(Selected ??= new SqlApproxDistinct())).Add(value!);
            }
            else if (item.Operation == SqlDecimalAverage.Name)
            {
                AddDecimalAverage(value!);
            }
            else if (SqlPreciseTotal.Supports(item.Operation))
            {
                ((SqlPreciseTotal)(Selected ??= new SqlPreciseTotal())).Add(value!, item.Operation);
            }
            else if (SqlMoments.Supports(item.Operation))
            {
                ((SqlMoments)(Selected ??= new SqlMoments())).Add(value!, Count);
            }
            else
            {
                AddOrderStatistic(item, value, compare);
            }
        }

        /// <summary>Adds one decimal observation.</summary>
        /// <param name="value">Non-null input.</param>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private void AddDecimalAverage(object value) => ((SqlDecimalAverage)(Selected ??= new SqlDecimalAverage())).Add(value);
    }
}

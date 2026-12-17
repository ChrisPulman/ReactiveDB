// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates grouped SQL expressions.</summary>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>Running aggregate state.</summary>
    private partial struct State
    {
        /// <summary>Updates bitwise or numeric state.</summary>
        /// <param name="item">Projection.</param>
        /// <param name="value">Input.</param>
        /// <param name="compare">Comparison.</param>
        private void AddBitwiseOrStatistic(in Projection item, object? value, Comparison<object?> compare)
        {
            if (SqlBitAggregate.Supports(item.Operation))
            {
                if (Selected is SqlBitAggregate bits)
                {
                    bits.Add(value!, item.Operation);
                }
                else
                {
                    Selected = new SqlBitAggregate(value!);
                }
            }
            else
            {
                AddStatistic(item, value, compare);
            }
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Transfers bounded running reductions to and from transient storage.</summary>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>Stores a running reduction.</summary>
    private partial struct State
    {
        /// <summary>Captures the count, numeric total and selected endpoint or moments.</summary>
        /// <returns>Cells accepted by the transient row encoding.</returns>
        internal readonly object?[] Save()
        {
            var moments = Selected as SqlDispersion;
            return [Count, _sum == default ? null : _sum.Save(), moments is null ? Selected : null, moments?.Save()];
        }

        /// <summary>Restores a captured reduction.</summary>
        /// <param name="cells">Cells produced by <see cref="Save"/>.</param>
        internal void Load(object?[] cells)
        {
            Count = (long)cells[0]!;
            _sum = cells[1] is object?[] total ? SqlSum.Load(total) : default;
            Selected = cells[3] is object?[] moments ? SqlDispersion.Load(moments) : cells[2];
        }
    }
}

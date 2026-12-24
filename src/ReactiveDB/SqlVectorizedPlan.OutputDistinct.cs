// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Eliminates duplicate keys before projecting scan results.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Physical key slots in DISTINCT ON order, including hidden keys.</summary>
    private (int Slot, bool Text)[]? _distinctSlots;

    /// <summary>Binds direct integral, Boolean or ordinal text selectors to the scan.</summary>
    /// <typeparam name="T">Input record type.</typeparam>
    /// <param name="keys">Bound key names in expression order.</param>
    /// <param name="columns">Projected aliases and direct source selectors.</param>
    /// <returns>Whether the batch scan can compare each key exactly.</returns>
    internal bool BindOutputDistinct<T>(string[] keys, Dictionary<string, Func<T, object?>> columns)
    {
        if (Computed || keys.Length == 0)
        {
            return false;
        }

        var slots = new (int Slot, bool Text)[keys.Length];
        for (var index = 0; index < keys.Length; index++)
        {
            var slot = columns.TryGetValue(keys[index], out var read) && SqlCollatedReader<T>.Policy(read) is null ? Slot(read, true, true) : -1;
            if (slot < 0)
            {
                return false;
            }

            slots[index] = (slot, _columns[slot].Kind == SqlVectorizedKind.Text);
        }

        _distinctSlots = slots;
        return true;
    }

    /// <summary>Compacts the predicate selection in place, keeping the first physical row for each key.</summary>
    /// <param name="scan">Current batch of table records.</param>
    /// <param name="selection">Physical row ordinals in input order.</param>
    /// <param name="count">Number of predicate matches.</param>
    /// <param name="seen">Membership retained by this enumeration.</param>
    /// <param name="token">Cancellation between probes.</param>
    /// <returns>Number of first occurrences in the batch.</returns>
    private int SelectDistinct(SqlVectorizedScan scan, int[] selection, int count, SqlIntegerSetLanes seen, CancellationToken token)
    {
        var slots = _distinctSlots!;
        var kept = 0;
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            var physical = _filter is null ? index : selection[index];
            for (var key = 0; key < slots.Length; key++)
            {
                var (slot, text) = slots[key];
                if (text)
                {
                    seen.SetText(key, scan.Texts(slot)[physical]);
                }
                else
                {
                    seen.Key[key] = scan.OrderKey(slot, physical);
                }
            }

            if (!seen.Accept())
            {
                continue;
            }

            selection[kept] = physical;
            kept++;
        }

        return kept;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Eliminates duplicate keys before projecting scan results.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Stored or calculated key slots in DISTINCT ON order, including hidden keys.</summary>
    private (int Slot, SqlVectorizedKind Kind, bool Calculated)[]? _distinctSlots;

    /// <summary>Binds integral, DOUBLE, Boolean or ordinal text selectors to the scan.</summary>
    /// <typeparam name="T">Input record type.</typeparam>
    /// <param name="keys">Bound key names in expression order.</param>
    /// <param name="columns">Projected aliases and direct source selectors.</param>
    /// <param name="names">Visible projection names for calculation reuse.</param>
    /// <returns>Whether the batch scan can compare each key exactly.</returns>
    internal bool BindOutputDistinct<T>(string[] keys, Dictionary<string, Func<T, object?>> columns, ReadOnlySpan<string> names)
    {
        if (keys.Length == 0)
        {
            return false;
        }

        var slots = new (int Slot, SqlVectorizedKind Kind, bool Calculated)[keys.Length];
        var written = 0;
        for (var index = 0; index < keys.Length; index++)
        {
            var read = SqlDistinct<T>.ResolveKey(keys[index], columns);
            if (SqlCollatedReader<T>.Policy(read) is not null)
            {
                return false;
            }

            var slot = BindNumericKey(keys[index], read, names);
            if (slot < 0)
            {
                slot = Slot(read, false, true);
                if (slot < 0)
                {
                    return false;
                }

                slots[written] = (slot, _columns[slot].Kind, false);
            }
            else
            {
                var step = _steps![slot];
                slots[written] = (slot, step.KeyKind, true);
                if (step.Fixed is { Wide: true })
                {
                    Array.Resize(ref slots, slots.Length + 1);
                    written++;
                    slots[written] = (~slot, SqlVectorizedKind.Int64, true);
                }
            }

            written++;
        }

        _distinctSlots = slots;
        return true;
    }

    /// <summary>Reads one selected key using the equality rules for its physical columns.</summary>
    /// <param name="scan">Current batch of table records.</param>
    /// <param name="computed">Evaluated arithmetic for this batch.</param>
    /// <param name="physical">Row ordinal before compaction.</param>
    /// <param name="seen">Reusable key storage for this enumeration.</param>
    /// <param name="offset">Remaining distinct rows to skip.</param>
    /// <returns>Whether this is a new key inside the requested page.</returns>
    private bool AcceptDistinct(SqlVectorizedScan scan, SqlComputedBatch? computed, int physical, SqlIntegerSetLanes seen, ref int offset)
    {
        var slots = _distinctSlots!;
        for (var key = 0; key < slots.Length; key++)
        {
            var (slot, kind, calculated) = slots[key];
            if (kind == SqlVectorizedKind.Text)
            {
                seen.SetText(key, scan.Texts(slot)[physical]);
                continue;
            }

            var lane = calculated ? computed!.OrderKey(slot, physical) : scan.OrderKey(slot, physical);
            if (kind == SqlVectorizedKind.Double)
            {
                seen.SetDouble(key, lane.Valid, lane.Bits);
            }
            else
            {
                seen.Key[key] = lane;
            }
        }

        if (!seen.Accept())
        {
            return false;
        }

        if (offset == 0)
        {
            return true;
        }

        offset--;
        return false;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Internal operation identifying integral distinct counts.</summary>
    private const string DistinctOperation = "COUNT DISTINCT";

    /// <summary>Column slots requiring distinct sets.</summary>
    private readonly HashSet<int> _distinct = [];

    /// <summary>Binds an integral COUNT DISTINCT argument.</summary>
    private bool DistinctItem(string operation, object reader, bool rows)
    {
        if (operation != CountOperation || rows)
        {
            return false;
        }

        var slot = Slot(reader, true);
        if (slot < 0)
        {
            return false;
        }

        _distinct.Add(slot);
        _items.Add((DistinctOperation, slot));
        return true;
    }

    /// <summary>Accumulates non-null selected integral values in execution-local sets.</summary>
    private void AccumulateDistinct(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        foreach (var slot in _distinct)
        {
            var values = new VectorBatch<long>(scan.Integers(slot), selection);
            var keys = _key < 0 ? default : new VectorBatch<long>(scan.Integers(_key), selection);
            for (var row = 0; row < values.Count; row++)
            {
                VectorOperators.CheckChunk(row, token);
                if (!values.TryRead(row, out var value))
                {
                    continue;
                }

                long? key = _key >= 0 && keys.TryRead(row, out var number) ? number : null;
                var identity = (slot, key);
                if (!run.Distinct.TryGetValue(identity, out var seen))
                {
                    seen = [];
                    run.Distinct.Add(identity, seen);
                }

                seen.Add(value);
            }
        }
    }

    /// <summary>Finishes a distinct count, including empty and all-null inputs.</summary>
    private static long DistinctResult(Run run, int slot, object? key) =>
        run.Distinct.TryGetValue((slot, key is null ? null : Convert.ToInt64(key)), out var seen) ? seen.Count : 0L;

    private sealed partial class Run
    {
        /// <summary>Gets distinct integral values indexed by column and nullable grouping key.</summary>
        internal Dictionary<(int Slot, long? Key), HashSet<long>> Distinct { get; } = [];
    }
}

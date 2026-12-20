// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Typed text reductions over selected scan positions.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Text slots needing count or extrema.</summary>
    private HashSet<int>? _textSlots;

    /// <summary>Accumulates each requested column once per batch.</summary>
    /// <param name="scan">Input vectors.</param>
    /// <param name="run">Execution state.</param>
    /// <param name="selection">Filtered positions.</param>
    /// <param name="token">Cancellation signal.</param>
    private void ReduceText(SqlVectorizedScan scan, Run run, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        run.TextGroups ??= new TextColumn?[_columns.Count];
        var keys = _key < 0 ? default : new VectorBatch<long>(GroupKeys(scan, run), selection);
        foreach (var slot in _textSlots!)
        {
            var column = run.TextGroups[slot] ??= new();
            var values = scan.Texts(slot);
            var count = selection?.Length ?? values.Length;
            for (var row = 0; row < count; row++)
            {
                VectorOperators.CheckChunk(row, token);
                var physical = selection.HasValue ? selection.Value.Span[row] : row;
                if (values[physical] is { } value)
                {
                    column.Get(_key >= 0, keys, row).Add(value, _extrema[slot]);
                }
            }
        }
    }

    /// <summary>Non-null text count and references to the first binary extrema.</summary>
    private struct TextGroup
    {
        /// <summary>Valid lane count.</summary>
        private long _count;

        /// <summary>Smallest text.</summary>
        private string? _minimum;

        /// <summary>Largest text.</summary>
        private string? _maximum;

        /// <summary>Processes one valid lane.</summary>
        /// <param name="value">Text from the input vector.</param>
        /// <param name="extrema">Whether any extrema were requested.</param>
        internal void Add(string value, bool extrema)
        {
            _count++;
            if (!extrema)
            {
                return;
            }

            if (_minimum is null || SqlComparison.CompareText(value, _minimum) < 0)
            {
                _minimum = value;
            }

            if (_maximum is null || SqlComparison.CompareText(value, _maximum) > 0)
            {
                _maximum = value;
            }
        }

        /// <summary>Boxes the result once for a group.</summary>
        /// <param name="operation">Reduction name.</param>
        /// <returns>Count or nullable text.</returns>
        internal readonly object? Result(string operation) => operation switch
        {
            CountOperation => _count,
            "MIN" => _minimum,
            _ => _maximum,
        };
    }

    /// <summary>States for one text column.</summary>
    private sealed class TextColumn
    {
        /// <summary>Allocated only for non-null grouping keys.</summary>
        private Dictionary<long, TextGroup>? _groups;

        /// <summary>Global or null-key state.</summary>
        private TextGroup _missing;

        /// <summary>Locates the state for a selected row.</summary>
        /// <param name="grouped">Whether grouping is enabled.</param>
        /// <param name="keys">Selected key lanes.</param>
        /// <param name="row">Logical position.</param>
        /// <returns>Mutable state for this lane.</returns>
        internal ref TextGroup Get(bool grouped, in VectorBatch<long> keys, int row) =>
            ref (grouped && keys.TryRead(row, out var key) ? ref CollectionsMarshal.GetValueRefOrAddDefault(_groups ??= [], key, out _) : ref _missing);

        /// <summary>Returns the default reduction for a group containing only null text.</summary>
        /// <param name="key">Grouping key.</param>
        /// <param name="operation">Reduction name.</param>
        /// <returns>Final value.</returns>
        internal object? Result(long? key, string operation)
        {
            var state = key.HasValue ? _groups?.GetValueOrDefault(key.Value) ?? default : _missing;
            return state.Result(operation);
        }
    }

    /// <summary>Text state for the current execution.</summary>
    private sealed partial class Run
    {
        /// <summary>Gets or sets text states indexed by column slot.</summary>
        internal TextColumn?[]? TextGroups { get; set; }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Chooses a key representation once per enumeration and validates batch widths.</summary>
/// <param name="operation">Membership and multiplicity policy.</param>
/// <param name="keyColumns">Optional copied column indexes in key order.</param>
internal sealed class IntegerSetProbe(IntegerSetOperation operation, int[]? keyColumns = null)
{
    /// <summary>Widths eligible for an inline pair key.</summary>
    private const int PairWidth = 2;

    /// <summary>Declared width from the first input batch.</summary>
    private int _width;

    /// <summary>Single-key duplicate elimination needs membership only.</summary>
    private HashSet<long>? _seen;

    /// <summary>Inline keys for one-column keys.</summary>
    private SetKeyState<long>? _singles;

    /// <summary>Inline keys for two-column keys.</summary>
    private SetKeyState<(long First, long Second)>? _pairs;

    /// <summary>Content-based keys for other widths.</summary>
    private IntegerSetIndex? _index;

    /// <summary>Reusable probe for arbitrary widths.</summary>
    private long[]? _scratch;

    /// <summary>Initializes the index and enforces a common input width.</summary>
    /// <param name="input">Next batch, including zero-row batches.</param>
    /// <exception cref="ArgumentException">The batch is null or changes width.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A selected column is outside the first batch width.</exception>
    internal void Bind(IntegerSetBatch input)
    {
        if (input is null || (_width != 0 && input.ColumnCount != _width))
        {
            throw new ArgumentException("Every set batch must supply the same number of columns.", nameof(input));
        }

        if (_width != 0)
        {
            return;
        }

        if (keyColumns is { } columns)
        {
            foreach (var column in columns)
            {
                if ((uint)column >= (uint)input.ColumnCount)
                {
                    throw new ArgumentOutOfRangeException(nameof(keyColumns), column, "Key column indexes must be within the input width.");
                }
            }
        }

        _width = input.ColumnCount;
        if (operation == IntegerSetOperation.UnionAll)
        {
            return;
        }

        Initialize();
    }

    /// <summary>Indexes an occurrence from a right operand.</summary>
    /// <param name="input">Bound input.</param>
    /// <param name="row">Logical lane.</param>
    internal void AddRight(IntegerSetBatch input, int row)
    {
        if (_singles is { } singles)
        {
            singles.AddRight(IntegerSetExtensions.Key(input[KeyColumn(0)], row));
            return;
        }

        if (_pairs is { } pairs)
        {
            pairs.AddRight((IntegerSetExtensions.Key(input[KeyColumn(0)], row), IntegerSetExtensions.Key(input[KeyColumn(1)], row)));
            return;
        }

        _index!.AddRight(Fill(input, row));
    }

    /// <summary>Consumes a logical row, preserving duplicate policy.</summary>
    /// <param name="input">Bound input.</param>
    /// <param name="row">Logical lane.</param>
    /// <returns>Whether to include this row.</returns>
    internal bool Accept(IntegerSetBatch input, int row)
    {
        if (_seen is { } seen)
        {
            return seen.Add(IntegerSetExtensions.Key(input[KeyColumn(0)], row));
        }

        return _singles is { } singles
            ? singles.Accept(IntegerSetExtensions.Key(input[KeyColumn(0)], row))
            : AcceptComposite(input, row);
    }

    /// <summary>Selects logical rows without copying their payload columns.</summary>
    /// <param name="input">Bound integer columns.</param>
    /// <param name="offset">First logical row.</param>
    /// <param name="length">Number of rows to inspect.</param>
    /// <param name="selected">Output acceptance bitmap relative to the offset.</param>
    /// <returns>The number of accepted rows.</returns>
    internal int Select(IntegerSetBatch input, int offset, int length, Span<ulong> selected)
    {
        selected.Clear();
        var count = 0;
        for (var row = 0; row < length; row++)
        {
            if (!Accept(input, row + offset))
            {
                continue;
            }

            selected[row / IntegerBatch.BitsPerWord] |= 1UL << (row % IntegerBatch.BitsPerWord);
            count++;
        }

        return count;
    }

    /// <summary>Reads retained counts only when SQL must promote to general row equality.</summary>
    /// <returns>Integer keys with their remaining multiplicities.</returns>
    internal IEnumerable<KeyValuePair<long[], long>> RetainedCounts()
    {
        if (_seen is { } seen)
        {
            foreach (var key in seen)
            {
                yield return new([key], 1);
            }
        }

        if (_singles is { } singles)
        {
            foreach (var pair in singles.Counts)
            {
                yield return new([pair.Key], pair.Value);
            }
        }

        if (_pairs is { } pairs)
        {
            foreach (var pair in pairs.Counts)
            {
                yield return new([pair.Key.First, pair.Key.Second], pair.Value);
            }
        }

        if (_index is { } index)
        {
            foreach (var pair in index.Counts)
            {
                yield return pair;
            }
        }
    }

    /// <summary>Selects compact storage for common key widths.</summary>
    private void Initialize()
    {
        var keyWidth = keyColumns?.Length ?? _width;
        if (keyWidth == 1 && operation == IntegerSetOperation.Union)
        {
            _seen = [];
        }
        else if (keyWidth == 1)
        {
            _singles = new(operation, null);
        }
        else if (keyWidth == PairWidth)
        {
            _pairs = new(operation, null);
        }
        else
        {
            _index = new(operation);
            _scratch = new long[keyWidth];
        }
    }

    /// <summary>Tests composite keys or accepts an unfiltered union.</summary>
    /// <param name="input">Bound input.</param>
    /// <param name="row">Logical lane.</param>
    /// <returns>Whether to retain this row.</returns>
    private bool AcceptComposite(IntegerSetBatch input, int row) =>
        _pairs is { } pairs
            ? pairs.Accept((IntegerSetExtensions.Key(input[KeyColumn(0)], row), IntegerSetExtensions.Key(input[KeyColumn(1)], row)))
            : _index is null || _index.Accept(Fill(input, row));

    /// <summary>Maps a key position to its input column.</summary>
    /// <param name="position">Position within the effective key.</param>
    /// <returns>The corresponding input column index.</returns>
    private int KeyColumn(int position) => keyColumns is null ? position : keyColumns[position];

    /// <summary>Reads a logical key through independent physical selections.</summary>
    /// <param name="input">Bound input.</param>
    /// <param name="row">Logical lane.</param>
    /// <returns>Borrowed key until the next probe.</returns>
    private ReadOnlySpan<long> Fill(IntegerSetBatch input, int row)
    {
        var scratch = _scratch!;
        for (var column = 0; column < scratch.Length; column++)
        {
            scratch[column] = IntegerSetExtensions.Key(input[KeyColumn(column)], row);
        }

        return scratch;
    }
}

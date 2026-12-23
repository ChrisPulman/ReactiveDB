// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Chooses a key representation once per enumeration and validates batch widths.</summary>
/// <param name="operation">Membership and multiplicity policy.</param>
internal sealed class IntegerSetProbe(IntegerSetOperation operation)
{
    /// <summary>Widths eligible for an inline pair key.</summary>
    private const int PairWidth = 2;

    /// <summary>Declared width from the first input batch.</summary>
    private int _width;

    /// <summary>Inline keys for two-column inputs.</summary>
    private SetKeyState<(long First, long Second)>? _pairs;

    /// <summary>Content-based keys for other widths.</summary>
    private IntegerSetIndex? _index;

    /// <summary>Reusable probe for arbitrary widths.</summary>
    private long[]? _scratch;

    /// <summary>Initializes the index and enforces a common input width.</summary>
    /// <param name="input">Next batch, including zero-row batches.</param>
    /// <exception cref="ArgumentException">The batch is null or changes width.</exception>
    internal void Bind(IntegerSetBatch input)
    {
        if (input is null || (_width != 0 && input.ColumnCount != _width))
        {
            throw new ArgumentException("Every set batch must supply the same number of columns.", nameof(input));
        }

        if (_width != 0 || operation == IntegerSetOperation.UnionAll)
        {
            _width = input.ColumnCount;
            return;
        }

        _width = input.ColumnCount;
        if (_width == PairWidth)
        {
            _pairs = new(operation, null);
        }
        else
        {
            _index = new(operation);
            _scratch = new long[_width];
        }
    }

    /// <summary>Indexes an occurrence from a right operand.</summary>
    /// <param name="input">Bound input.</param>
    /// <param name="row">Logical lane.</param>
    internal void AddRight(IntegerSetBatch input, int row)
    {
        if (_pairs is { } pairs)
        {
            pairs.AddRight((IntegerSetExtensions.Key(input[0], row), IntegerSetExtensions.Key(input[1], row)));
            return;
        }

        _index!.AddRight(Fill(input, row));
    }

    /// <summary>Consumes a logical row, preserving duplicate policy.</summary>
    /// <param name="input">Bound input.</param>
    /// <param name="row">Logical lane.</param>
    /// <returns>Whether to include this row.</returns>
    internal bool Accept(IntegerSetBatch input, int row) =>
        _pairs is { } pairs
            ? pairs.Accept((IntegerSetExtensions.Key(input[0], row), IntegerSetExtensions.Key(input[1], row)))
            : _index is null || _index.Accept(Fill(input, row));

    /// <summary>Reads a logical key through independent physical selections.</summary>
    /// <param name="input">Bound input.</param>
    /// <param name="row">Logical lane.</param>
    /// <returns>Borrowed key until the next probe.</returns>
    private ReadOnlySpan<long> Fill(IntegerSetBatch input, int row)
    {
        var scratch = _scratch!;
        for (var column = 0; column < scratch.Length; column++)
        {
            scratch[column] = IntegerSetExtensions.Key(input[column], row);
        }

        return scratch;
    }
}

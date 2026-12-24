// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Accumulates selected and nullable integer statistics.</summary>
internal static class IntegerStatisticsSparse
{
    /// <summary>Measures valid logical lanes in a batch.</summary>
    /// <param name="batch">Borrowed integer values and lane metadata.</param>
    /// <param name="token">Processing cancellation.</param>
    /// <returns>Exact moments for the valid lanes.</returns>
    internal static IntegerMoments Measure(in IntegerBatch batch, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (batch.Validity is null && batch.Selection is { } selection)
        {
            return MeasureSelection(batch.Values.Span, selection.Span, token);
        }

        var view = new BatchView(batch);
        long count = 0;
        long sum = 0;
        Int128 squares = 0;
        for (var lane = 0; lane < batch.Count; lane++)
        {
            token.ThrowIfCancellationRequested();
            if (!view.TryGet(lane, out var value))
            {
                continue;
            }

            count++;
            sum += value;
            squares += (long)value * value;
        }

        return new(count, sum, squares);
    }

    /// <summary>Measures pairs of valid logical lanes in two batches.</summary>
    /// <param name="x">Predictor values and lane metadata.</param>
    /// <param name="y">Response values and lane metadata.</param>
    /// <param name="token">Processing cancellation.</param>
    /// <returns>Exact paired moments and cross products.</returns>
    internal static IntegerRegression Regress(in IntegerBatch x, in IntegerBatch y, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var left = new BatchView(x);
        var right = new BatchView(y);
        long count = 0;
        long sumX = 0;
        long sumY = 0;
        Int128 squaresX = 0;
        Int128 squaresY = 0;
        Int128 products = 0;
        for (var lane = 0; lane < x.Count; lane++)
        {
            token.ThrowIfCancellationRequested();
            var validX = left.TryGet(lane, out var valueX);
            var validY = right.TryGet(lane, out var valueY);
            if (!validX || !validY)
            {
                continue;
            }

            count++;
            sumX += valueX;
            sumY += valueY;
            squaresX += (long)valueX * valueX;
            squaresY += (long)valueY * valueY;
            products += (long)valueX * valueY;
        }

        return new(new(count, sumX, squaresX), new(count, sumY, squaresY), products);
    }

    /// <summary>Reduces a non-null selection without testing a validity mask for each lane.</summary>
    /// <param name="values">Physical values.</param>
    /// <param name="selection">Logical lane indices.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Exact moments for selected values.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A borrowed index is outside the input.</exception>
    private static IntegerMoments MeasureSelection(ReadOnlySpan<int> values, ReadOnlySpan<int> selection, CancellationToken token)
    {
        long sum = 0;
        Int128 squares = 0;
        foreach (var index in selection)
        {
            token.ThrowIfCancellationRequested();
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, values.Length);
            long value = values[index];
            sum += value;
            squares += value * value;
        }

        return new(selection.Length, sum, squares);
    }

    /// <summary>A span view of the physical data and optional logical lane metadata.</summary>
    private readonly ref struct BatchView
    {
        /// <summary>Physical values.</summary>
        private readonly ReadOnlySpan<int> _values;

        /// <summary>Optional physical validity bits.</summary>
        private readonly ReadOnlySpan<ulong> _validity;

        /// <summary>Optional logical selection indices.</summary>
        private readonly ReadOnlySpan<int> _selection;

        /// <summary>Whether validity was supplied.</summary>
        private readonly bool _hasValidity;

        /// <summary>Whether a selection was supplied.</summary>
        private readonly bool _hasSelection;

        /// <summary>Initializes a new instance of the <see cref="BatchView"/> struct.</summary>
        /// <param name="batch">Borrowed data.</param>
        internal BatchView(in IntegerBatch batch)
        {
            _values = batch.Values.Span;
            _hasValidity = batch.Validity.HasValue;
            _validity = batch.Validity is { } validity ? validity.Span : default;
            _hasSelection = batch.Selection.HasValue;
            _selection = batch.Selection is { } selection ? selection.Span : default;
        }

        /// <summary>Gets a selected value when its physical lane is valid.</summary>
        /// <param name="lane">Logical lane.</param>
        /// <param name="value">Physical value or zero for null.</param>
        /// <returns>Whether the lane is valid.</returns>
        /// <exception cref="ArgumentOutOfRangeException">A selected index is outside the physical values.</exception>
        internal bool TryGet(int lane, out int value)
        {
            var index = _hasSelection ? _selection[lane] : lane;
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _values.Length);
            if (_hasValidity && (_validity[index / IntegerBatch.BitsPerWord] & (1UL << (index % IntegerBatch.BitsPerWord))) == 0)
            {
                value = 0;
                return false;
            }

            value = _values[index];
            return true;
        }
    }
}

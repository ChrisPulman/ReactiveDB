// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Dense values and prefix counts for one ordered expression.</summary>
/// <typeparam name="T">Source row.</typeparam>
internal sealed class SqlNonNulls<T>
{
    /// <summary>Non-null value count before each sorted position.</summary>
    private readonly int[] _prefix;

    /// <summary>Values in sorted order without null cells.</summary>
    private readonly object?[] _values;

    /// <summary>Initializes a new instance of the <see cref="SqlNonNulls{T}"/> class.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="indices">Sorted indices.</param>
    /// <param name="read">Expression selector.</param>
    /// <param name="token">Query cancellation.</param>
    internal SqlNonNulls(List<T> rows, int[] indices, Func<T, object?> read, CancellationToken token)
    {
        _prefix = new int[indices.Length + 1];
        _values = new object?[indices.Length];
        var count = 0;
        for (var index = 0; index < indices.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var value = read(rows[indices[index]]);
            if (value is not null)
            {
                _values[count] = value;
                count++;
            }

            _prefix[index + 1] = count;
        }
    }

    /// <summary>Reads a preceding or following non-null value in the current partition.</summary>
    /// <param name="frame">Current position.</param>
    /// <param name="distance">Signed nonzero offset.</param>
    /// <param name="fallback">Optional default expression.</param>
    /// <returns>Value or default when outside the partition.</returns>
    internal object? Offset(in SqlWindowCall<T>.Frame frame, int distance, Func<T, object?>? fallback)
    {
        var target = distance < 0 ? _prefix[frame.Position] + distance : _prefix[frame.Position + 1] + (long)distance - 1;
        return target >= _prefix[frame.Start] && target < _prefix[frame.End] ? _values[target] : fallback?.Invoke(frame.At(frame.Position));
    }

    /// <summary>Reads a non-null ordinal after clipping the exclusion to dense positions.</summary>
    /// <param name="frame">Current frame.</param>
    /// <param name="ordinal">One-based ordinal or zero for the last value.</param>
    /// <returns>Visible value or null.</returns>
    internal object? Value(in SqlWindowCall<T>.Frame frame, int ordinal)
    {
        var keep = frame.Gap.Keep;
        var retained = keep >= 0 && _prefix[keep] != _prefix[keep + 1] ? _prefix[keep] : -1;
        var gap = new SqlFrameGap(_prefix[frame.Gap.Start], _prefix[frame.Gap.End], retained);
        var lower = _prefix[frame.Lower];
        var length = _prefix[frame.Upper] - lower - gap.Count;
        var position = ordinal == 0 ? length : ordinal;
        return position > 0 && position <= length ? _values[gap.Map(lower + (position - 1))] : null;
    }
}

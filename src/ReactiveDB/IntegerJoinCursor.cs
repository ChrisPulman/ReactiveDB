// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resumes ordered join output across bounded destination buffers.</summary>
/// <param name="index">The ordered build-side index.</param>
/// <param name="kind">The join semantics.</param>
internal sealed class IntegerJoinCursor(VectorJoinIndex<long> index, IntegerJoinKind kind)
{
    /// <summary>Tracks build rows only when unmatched right output is required.</summary>
    private readonly bool[]? _matched = kind is IntegerJoinKind.Right or IntegerJoinKind.Full ? new bool[index.Count] : null;

    /// <summary>Logical offset within this probe batch.</summary>
    private int _probeRow;

    /// <summary>Global left offset.</summary>
    private long _leftRow;

    /// <summary>Pending duplicate, or minus one to read a new key.</summary>
    private int _nextBuild = -1;

    /// <summary>Global right offset during the final drain.</summary>
    private int _finishRow;

    /// <summary>Reads output for the current batch until a zero result releases that batch.</summary>
    /// <param name="batch">The unchanged current probe batch.</param>
    /// <param name="destination">A nonempty output buffer.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The number of output matches written.</returns>
    internal int Read(in IntegerBatch batch, Span<IntegerJoinMatch> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var written = 0;
        while (_probeRow < batch.Count && written < destination.Length)
        {
            token.ThrowIfCancellationRequested();
            if (_nextBuild < 0 && IntegerJoinKeys.TryRead(batch, _probeRow, out var key))
            {
                _nextBuild = index.First(key);
            }

            written += Emit(destination[written..]);
        }

        if (written == 0)
        {
            _probeRow = 0;
        }

        return written;
    }

    /// <summary>Reads unmatched build rows after every probe batch has completed.</summary>
    /// <param name="destination">A nonempty output buffer.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The number of unmatched build rows written.</returns>
    internal int Finish(Span<IntegerJoinMatch> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var written = 0;
        if (_matched is not { } matched)
        {
            return written;
        }

        while (_finishRow < matched.Length && written < destination.Length)
        {
            token.ThrowIfCancellationRequested();
            var row = _finishRow++;
            if (matched[row])
            {
                continue;
            }

            destination[written] = new(null, row);
            written++;
        }

        return written;
    }

    /// <summary>Emits at most one result and retains the next duplicate.</summary>
    /// <param name="output">Nonempty remaining space.</param>
    /// <returns>Zero or one output row.</returns>
    private int Emit(Span<IntegerJoinMatch> output)
    {
        var right = _nextBuild;
        if (right < 0 || kind is IntegerJoinKind.Semi or IntegerJoinKind.Anti)
        {
            var left = _leftRow;
            AdvanceProbe();
            if (right >= 0 ? kind != IntegerJoinKind.Semi : kind is not (IntegerJoinKind.Left or IntegerJoinKind.Full or IntegerJoinKind.Anti))
            {
                return 0;
            }

            output[0] = new(left, null);
            return 1;
        }

        output[0] = new(_leftRow, right);
        if (_matched is { } matched)
        {
            matched[right] = true;
        }

        _nextBuild = index.Next(right);
        if (_nextBuild < 0)
        {
            AdvanceProbe();
        }

        return 1;
    }

    /// <summary>Advances the logical probe position after its output is exhausted.</summary>
    private void AdvanceProbe()
    {
        _probeRow++;
        _leftRow++;
        _nextBuild = -1;
    }
}

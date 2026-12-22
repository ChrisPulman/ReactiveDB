// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Indexes partition ranks for allocation-free frame order statistics.</summary>
internal sealed class SqlWindowRanks
{
    /// <summary>Bits per packed block.</summary>
    private const int Width = 32;

    /// <summary>Count before each block and the zero-bit positions within it.</summary>
    private readonly (int Count, uint Mask)[][] _blocks;

    /// <summary>Start of the one-bit group per level.</summary>
    private readonly int[] _offsets;

    /// <summary>Initializes a new instance of the <see cref="SqlWindowRanks"/> class.</summary>
    /// <param name="ranks">A permutation of the partition ranks in partition order.</param>
    /// <param name="token">The cancellation token.</param>
    internal SqlWindowRanks(int[] ranks, CancellationToken token)
        : this(ranks, null, token)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SqlWindowRanks"/> class using available sort storage.</summary>
    /// <param name="ranks">Zero-based row or peer ranks in partition order.</param>
    /// <param name="scratch">Consumed permutation with the same length as the rank array, or null to allocate one.</param>
    /// <param name="token">Query cancellation.</param>
    internal SqlWindowRanks(int[] ranks, int[]? scratch, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var levels = 1 + BitOperations.Log2((uint)Math.Max(0, ranks.Length - 1));
        _blocks = new (int Count, uint Mask)[levels][];
        _offsets = new int[levels];
        var current = (int[])ranks.Clone();
        var next = scratch ?? new int[ranks.Length];
        for (var level = 0; level < levels; level++)
        {
            token.ThrowIfCancellationRequested();
            var bit = levels - level - 1;
            var prefix = new (int Count, uint Mask)[(ranks.Length / Width) + 1];
            var count = 0;
            for (var index = 0; index < current.Length; index++)
            {
                token.ThrowIfCancellationRequested();

                if (((current[index] >> bit) & 1) == 0)
                {
                    prefix[index / Width].Mask |= 1U << (index % Width);
                    count++;
                }

                if ((index + 1) % Width == 0)
                {
                    prefix[(index + 1) / Width].Count = count;
                }
            }

            _blocks[level] = prefix;
            _offsets[level] = count;
            var zero = 0;
            var one = _offsets[level];
            for (var index = 0; index < current.Length; index++)
            {
                token.ThrowIfCancellationRequested();

                if (((current[index] >> bit) & 1) == 0)
                {
                    next[zero] = current[index];
                    zero++;
                }
                else
                {
                    next[one] = current[index];
                    one++;
                }
            }

            (current, next) = (next, current);
        }
    }

    /// <summary>Counts ranks strictly below a threshold within a contiguous frame.</summary>
    /// <param name="lower">The inclusive frame start.</param>
    /// <param name="upper">The exclusive frame end.</param>
    /// <param name="threshold">The rank threshold from zero through the partition length.</param>
    /// <returns>The number of frame ranks below the threshold.</returns>
    internal int Less(int lower, int upper, int threshold)
    {
        if (threshold == 0)
        {
            return 0;
        }

        if ((uint)threshold >= (1U << _blocks.Length))
        {
            return upper - lower;
        }

        var count = 0;
        for (var level = 0; level < _blocks.Length; level++)
        {
            var prefix = _blocks[level];
            var start = Before(prefix, lower);
            var end = Before(prefix, upper);
            if (((threshold >> (_blocks.Length - level - 1)) & 1) == 0)
            {
                lower = start;
                upper = end;
            }
            else
            {
                count += end - start;
                var offset = _offsets[level];
                lower = offset + (lower - start);
                upper = offset + (upper - end);
            }
        }

        return count;
    }

    /// <summary>Selects the rank at a one-based ordinal within a frame.</summary>
    /// <param name="lower">The inclusive frame start.</param>
    /// <param name="upper">The exclusive frame end.</param>
    /// <param name="gap">The clipped exclusion interval and optional retained position.</param>
    /// <param name="ordinal">The valid one-based ordinal.</param>
    /// <returns>The selected rank.</returns>
    internal int Select(int lower, int upper, SqlFrameGap gap, int ordinal)
    {
        if (gap.End == gap.Start)
        {
            return SelectRange(lower, upper, ordinal);
        }

        var a = lower;
        var b = gap.Start;
        var c = gap.End;
        var d = upper;
        var e = gap.Keep >= 0 ? gap.Keep : upper;
        var f = gap.Keep >= 0 ? gap.Keep + 1 : upper;
        var rank = 0;
        for (var level = 0; level < _blocks.Length; level++)
        {
            var prefix = _blocks[level];
            var zeros = Before(prefix, b) - Before(prefix, a) + Before(prefix, d) - Before(prefix, c) + Before(prefix, f) - Before(prefix, e);
            if (ordinal <= zeros)
            {
                a = Before(prefix, a);
                b = Before(prefix, b);
                c = Before(prefix, c);
                d = Before(prefix, d);
                e = Before(prefix, e);
                f = Before(prefix, f);
            }
            else
            {
                ordinal -= zeros;
                rank |= 1 << (_blocks.Length - level - 1);
                var offset = _offsets[level];
                a = offset + (a - Before(prefix, a));
                b = offset + (b - Before(prefix, b));
                c = offset + (c - Before(prefix, c));
                d = offset + (d - Before(prefix, d));
                e = offset + (e - Before(prefix, e));
                f = offset + (f - Before(prefix, f));
            }
        }

        return rank;
    }

    /// <summary>Counts zeros before a partition position.</summary>
    /// <param name="blocks">Packed level.</param>
    /// <param name="position">Exclusive end.</param>
    /// <returns>Prefix cardinality.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Before((int Count, uint Mask)[] blocks, int position)
    {
        var block = blocks[position / Width];
        return block.Count + BitOperations.PopCount(block.Mask & ((1U << (position % Width)) - 1));
    }

    /// <summary>Selects from a contiguous frame using two prefix lookups per level.</summary>
    /// <param name="lower">Inclusive lower bound.</param>
    /// <param name="upper">Exclusive upper bound.</param>
    /// <param name="ordinal">One-based position.</param>
    /// <returns>The partition rank.</returns>
    private int SelectRange(int lower, int upper, int ordinal)
    {
        var rank = 0;
        for (var level = 0; level < _blocks.Length; level++)
        {
            var prefix = _blocks[level];
            var start = Before(prefix, lower);
            var end = Before(prefix, upper);
            var zeros = end - start;
            if (ordinal <= zeros)
            {
                lower = start;
                upper = end;
            }
            else
            {
                ordinal -= zeros;
                rank |= 1 << (_blocks.Length - level - 1);
                var offset = _offsets[level];
                lower = offset + (lower - start);
                upper = offset + (upper - end);
            }
        }

        return rank;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Computes argument-ordered ranks within a clipped window frame.</summary>
/// <typeparam name="T">Window input row.</typeparam>
internal sealed class SqlOrderedRank<T>
{
    /// <summary>Bucket distribution function.</summary>
    private const string Tile = "NTILE";

    /// <summary>Cumulative distribution function.</summary>
    private const string Cumulative = "CUME_DIST";

    /// <summary>Percent rank function.</summary>
    private const string Percent = "PERCENT_RANK";

    /// <summary>First sorted position of the current partition.</summary>
    private int _start = -1;

    /// <summary>Secondary order position or first position of the peer group.</summary>
    private int[] _positions = [];

    /// <summary>Partition index for counting preceding frame members.</summary>
    private SqlWindowRanks _index = null!;

    /// <summary>Binds ordering terms once and allocates mutable state per enumeration.</summary>
    /// <param name="name">Output column.</param>
    /// <param name="kind">Normalized ranking function.</param>
    /// <param name="arguments">Arguments preceding the ordering clause.</param>
    /// <param name="ordering">Secondary order terms.</param>
    /// <param name="columns">Input bindings.</param>
    /// <param name="outer">Enclosing scope.</param>
    /// <param name="declaration">SQL result type.</param>
    /// <returns>Factory for an isolated evaluation.</returns>
    /// <exception cref="FormatException">Invalid ordering or arity.</exception>
    internal static Func<CancellationToken, SqlWindowCall<T>> Bind(
        string name,
        string kind,
        string arguments,
        string ordering,
        Dictionary<string, Func<T, object?>> columns,
        SqlCorrelation? outer,
        out string declaration)
    {
        var tile = kind == Tile;
        if (!Supported(kind) || ordering.Length == 0 || tile == string.IsNullOrWhiteSpace(arguments))
        {
            throw new FormatException("Invalid ordered ranking arguments.");
        }

        var buckets = tile ? SqlWindowOrdinal.Bind(arguments, columns, outer) : null;
        var terms = SqlOrderedValues<T>.Bind(ordering, columns, string.Empty, false, outer: outer);
        var peers = kind is not ("ROW_NUMBER" or Tile);
        declaration = kind is Percent or Cumulative ? "DOUBLE" : "BIGINT";
        return token =>
        {
            var state = new SqlOrderedRank<T>();
            return new(name, frame =>
            {
                if (state._start != frame.Start)
                {
                    state.Build(frame, terms, peers, token);
                }

                return state.Evaluate(frame, kind, buckets);
            });
        };

        static bool Supported(string name) => name is "ROW_NUMBER" or "RANK" or Percent or Cumulative or Tile;
    }

    /// <summary>Indexes the partition once using either peer ranks or stable row positions.</summary>
    /// <param name="frame">Partition boundaries.</param>
    /// <param name="terms">Argument order expressions.</param>
    /// <param name="peers">Whether tied rows share their first position.</param>
    /// <param name="token">Query cancellation.</param>
    private void Build(in SqlWindowCall<T>.Frame frame, SqlOrderedValues<T>.Term[] terms, bool peers, CancellationToken token)
    {
        _start = frame.Start;
        _positions = new int[frame.End - frame.Start];
        var order = SqlWindowSecondary<T>.Sort(frame, terms, peers ? _positions : null, token);
        if (!peers)
        {
            for (var i = 0; i < order.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                _positions[order[i]] = i;
            }
        }

        _index = new(_positions, order, token);
    }

    /// <summary>Reads the current row's position within the eligible frame.</summary>
    /// <param name="frame">Current window.</param>
    /// <param name="kind">Ranking operation.</param>
    /// <param name="buckets">Optional bucket count expression.</param>
    /// <returns>SQL integer or fractional result.</returns>
    private object? Evaluate(in SqlWindowCall<T>.Frame frame, string kind, Func<T, int>? buckets)
    {
        var length = frame.Length;
        if (length == 0)
        {
            return null;
        }

        var threshold = _positions[frame.Position - _start] + (kind == Cumulative ? 1 : 0);
        var count = _index.Less(frame.Lower - _start, frame.Upper - _start, threshold);
        var gap = frame.Gap;
        if (gap.Start < gap.End)
        {
            count -= _index.Less(gap.Start - _start, gap.End - _start, threshold);
            if (gap.Keep >= 0 && _positions[gap.Keep - _start] < threshold)
            {
                count++;
            }
        }

        return kind switch
        {
            Percent => length == 1 ? 0D : (double)count / (length - 1),
            Cumulative => (double)count / length,
            Tile => (object)SqlWindowCall<T>.Frame.Tile(buckets!(frame.At(frame.Position)), length, Math.Min(count, length - 1)),
            _ => count + 1L,
        };
    }
}

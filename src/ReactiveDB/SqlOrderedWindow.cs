// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Selects ordered frame values without sorting the frame for every row.</summary>
/// <typeparam name="T">Window input.</typeparam>
internal sealed partial class SqlOrderedWindow<T>
{
    /// <summary>First source position of the indexed partition.</summary>
    private int _start = -1;

    /// <summary>Value by secondary rank, with ignored nulls at the end.</summary>
    private object?[] _values = [];

    /// <summary>Count of eligible positions before each physical position.</summary>
    private int[] _counts = [];

    /// <summary>Partition-local rank lookup.</summary>
    private SqlWindowRanks _ranks = null!;

    /// <summary>Binds the value, ordinal and order expressions once per plan.</summary>
    /// <param name="name">Output label.</param>
    /// <param name="kind">Normalized function name.</param>
    /// <param name="arguments">Value and optional ordinal.</param>
    /// <param name="options">Secondary sort terms and whether to skip null values.</param>
    /// <param name="columns">Input bindings.</param>
    /// <param name="outer">Enclosing scope.</param>
    /// <param name="declaration">Bound value declaration for the selected result.</param>
    /// <returns>Execution factory.</returns>
    /// <exception cref="FormatException">Invalid argument count or missing sort key.</exception>
    internal static Func<CancellationToken, SqlWindowCall<T>> Bind(
        string name,
        string kind,
        string arguments,
        (string Ordering, bool Ignore) options,
        Dictionary<string, Func<T, object?>> columns,
        SqlCorrelation? outer,
        out string? declaration)
    {
        if (kind is "LAG" or "LEAD")
        {
            return BindOffset(name, kind, arguments, options, columns, outer, out declaration);
        }

        const int nthArity = 2;
        var args = SqlGrammar.Split(arguments);
        if (options.Ordering.Length == 0 || args.Length != (kind == "NTH_VALUE" ? nthArity : 1))
        {
            throw new FormatException("Invalid ordered window arguments.");
        }

        var ordinal = args.Length == nthArity ? SqlWindowOrdinal.Bind(args[1], columns, outer) : null;
        var last = kind == "LAST_VALUE";
        var read = new SqlExpression<T>(args[0], columns) { Outer = outer }.Bind();
        declaration = SqlTypeInspection.Declaration(read);
        var terms = SqlOrderedValues<T>.Bind(options.Ordering, columns, string.Empty, false, outer: outer);
        return token =>
        {
            var index = new SqlOrderedWindow<T>();
            return new(name, frame =>
            {
                if (frame.Start != index._start)
                {
                    index.Build(frame, terms, read, options.Ignore, token);
                }

                return index.Select(frame, ordinal?.Invoke(frame.At(frame.Position)) ?? 1, last);
            });
        };
    }

    /// <summary>Indexes non-null values first so ignored rows never consume a requested rank.</summary>
    /// <param name="frame">Partition boundaries.</param>
    /// <param name="terms">Ordering keys.</param>
    /// <param name="read">Value selector.</param>
    /// <param name="ignore">Skip nulls.</param>
    /// <param name="token">Query cancellation.</param>
    private void Build(in SqlWindowCall<T>.Frame frame, SqlOrderedValues<T>.Term[] terms, Func<T, object?> read, bool ignore, CancellationToken token)
    {
        var order = SqlWindowSecondary<T>.Sort(frame, terms, token);
        _start = frame.Start;
        _values = new object?[order.Length];
        _counts = new int[order.Length + 1];
        var ranks = new int[order.Length];
        if (_before is not null)
        {
            _before = new int[order.Length];
        }

        var next = 0;
        var tail = order.Length;
        foreach (var position in order)
        {
            token.ThrowIfCancellationRequested();
            var value = read(frame.At(_start + position));
            if (_before is not null)
            {
                _before[position] = next;
            }

            if (ignore && value is null)
            {
                tail--;
                ranks[position] = tail;
                continue;
            }

            _counts[position + 1] = 1;
            ranks[position] = next;
            _values[next] = value;
            next++;
        }

        for (var i = 1; i < _counts.Length; i++)
        {
            _counts[i] += _counts[i - 1];
        }

        _ranks = new(ranks, order, token);
    }

    /// <summary>Applies clipped exclusions before selecting a value.</summary>
    /// <param name="frame">Current frame.</param>
    /// <param name="ordinal">One-based ordinal.</param>
    /// <param name="last">Select the final eligible value.</param>
    /// <returns>Selected field or SQL null.</returns>
    private object? Select(in SqlWindowCall<T>.Frame frame, int ordinal, bool last)
    {
        var (lower, upper, gap, count) = Bounds(frame);
        return ordinal > count ? null : _values[_ranks.Select(lower, upper, gap, last ? count : ordinal)];
    }

    /// <summary>Clips the visible rows and translates physical positions to the partition.</summary>
    /// <param name="frame">Current frame.</param>
    /// <returns>Relative bounds, exclusion and eligible row count.</returns>
    private (int Lower, int Upper, SqlFrameGap Gap, int Count) Bounds(in SqlWindowCall<T>.Frame frame)
    {
        var lower = frame.Lower - _start;
        var upper = frame.Upper - _start;
        var count = _counts[upper] - _counts[lower];
        var gap = frame.Gap;
        if (gap.End > gap.Start)
        {
            gap = new(gap.Start - _start, gap.End - _start, gap.Keep - _start);
            count -= _counts[gap.End] - _counts[gap.Start];
            if (gap.Keep >= 0)
            {
                count += _counts[gap.Keep + 1] - _counts[gap.Keep];
            }
        }

        return (lower, upper, gap, count);
    }
}

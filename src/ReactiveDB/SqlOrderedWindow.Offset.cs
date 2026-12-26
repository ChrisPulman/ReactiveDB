// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Implements frame-local navigation using the ordered value index.</summary>
internal sealed partial class SqlOrderedWindow<T>
{
    /// <summary>Number of eligible keys before each row, including the insertion point for a skipped null.</summary>
    private int[]? _before;

    /// <summary>Binds frame-relative lag and lead with stable argument ordering.</summary>
    /// <param name="name">Output label.</param>
    /// <param name="kind">Lag or lead.</param>
    /// <param name="arguments">Value, optional distance and optional default.</param>
    /// <param name="options">Order and null treatment.</param>
    /// <param name="columns">Input bindings.</param>
    /// <param name="outer">Enclosing scope.</param>
    /// <param name="declaration">Compatible value and default type.</param>
    /// <returns>Factory for one enumeration.</returns>
    /// <exception cref="FormatException">Invalid argument count or ordering.</exception>
    private static Func<CancellationToken, SqlWindowCall<T>> BindOffset(
        string name,
        string kind,
        string arguments,
        (string Ordering, bool Ignore) options,
        Dictionary<string, Func<T, object?>> columns,
        SqlCorrelation? outer,
        out string? declaration)
    {
        const int maximum = 3;
        var args = SqlGrammar.Split(arguments);
        if (options.Ordering.Length == 0 || args.Length > maximum || arguments.Length == 0)
        {
            throw new FormatException("Invalid ordered navigation arguments.");
        }

        var value = new SqlExpression<T>(args[0], columns) { Outer = outer }.Bind();
        var offset = args.Length == 1 ? null : new SqlExpression<T>(args[1], columns) { Outer = outer }.Bind();
        var fallback = args.Length == maximum ? new SqlExpression<T>(args[^1], columns) { Outer = outer }.Bind() : null;
        var terms = SqlOrderedValues<T>.Bind(options.Ordering, columns, string.Empty, false, outer: outer);
        var lead = kind == "LEAD";
        declaration = fallback is null ? SqlTypeInspection.Declaration(value) : SqlNavigationDefault<T>.Bind(ref value, ref fallback);
        return token =>
        {
            var state = new SqlOrderedWindow<T> { _before = [] };
            return new(name, frame =>
            {
                if (state._start != frame.Start)
                {
                    state.Build(frame, terms, value, options.Ignore, token);
                }

                var distance = offset is null ? 1 : SqlWindowOffset.Read(offset(frame.At(frame.Position)));
                return state.Navigate(frame, distance, lead, fallback);
            });
        };
    }

    /// <summary>Finds an eligible neighbor without enumerating or sorting the frame.</summary>
    /// <param name="frame">Current window.</param>
    /// <param name="distance">Nonnegative offset.</param>
    /// <param name="lead">Whether to move forward.</param>
    /// <param name="fallback">Expression evaluated only when no neighbor exists.</param>
    /// <returns>Selected value or fallback.</returns>
    private object? Navigate(in SqlWindowCall<T>.Frame frame, int distance, bool lead, Func<T, object?>? fallback)
    {
        var position = frame.Position - _start;
        var before = _before![position];
        var included = _counts[position + 1] - _counts[position];
        if (distance == 0)
        {
            return included == 0 ? null : _values[before];
        }

        var (lower, upper, gap, count) = Bounds(frame);
        var threshold = lead ? before + included : before;
        var preceding = _ranks.Less(lower, upper, threshold);
        if (gap.Start < gap.End)
        {
            preceding -= _ranks.Less(gap.Start, gap.End, threshold);
            if (gap.Keep >= 0 && lead)
            {
                preceding += included;
            }
        }

        var ordinal = lead ? (long)preceding + distance : preceding + 1L - distance;
        return Neighbor(frame, (lower, upper, gap, count), ordinal, fallback);
    }

    /// <summary>Reads a neighbor or evaluates its fallback only outside the frame.</summary>
    /// <param name="frame">Current window.</param>
    /// <param name="bounds">Partition-relative bounds and eligible count.</param>
    /// <param name="ordinal">One-based requested position.</param>
    /// <param name="fallback">Optional default expression.</param>
    /// <returns>Neighbor value or default.</returns>
    private object? Neighbor(in SqlWindowCall<T>.Frame frame, (int Lower, int Upper, SqlFrameGap Gap, int Count) bounds, long ordinal, Func<T, object?>? fallback)
    {
        var (lower, upper, gap, count) = bounds;
        return ordinal < 1 || ordinal > count
            ? fallback?.Invoke(frame.At(frame.Position))
            : _values[_ranks.Select(lower, upper, gap, (int)ordinal)];
    }
}

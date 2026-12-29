// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Executes bounded typed WHERE filters over generated integers.</summary>
internal sealed partial class SqlSeries
{
    /// <summary>Maximum number of generated values buffered per enumeration.</summary>
    private const int FilterCapacity = 256;

    /// <summary>Recognizes only a direct column and two signed integral literals, after ordinary binding.</summary>
    private static readonly Regex Between = new(
        @"\A(?<column>[a-zA-Z_][a-zA-Z_0-9]*)\s+BETWEEN\s+(?<lower>[+-]?[0-9]+)\s+AND\s+(?<upper>[+-]?[0-9]+)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Creates a typed batch filter, or leaves general predicates on the scalar path.</summary>
    /// <param name="filter">Already bound WHERE text.</param>
    /// <returns>Filtered values if the predicate can be evaluated without boxing.</returns>
    internal IAsyncEnumerable<long>? BatchFilter(string filter)
    {
        var match = Between.Match(filter);
        return match.Success
            && match.Groups[nameof(column)].ValueSpan.Equals(column, StringComparison.OrdinalIgnoreCase)
            && long.TryParse(match.Groups["lower"].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var lower)
            && long.TryParse(match.Groups["upper"].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var upper)
            ? new BetweenScan(this, lower, upper)
            : null;
    }

    /// <summary>Compacts a block in place without reordering matches or examining unused lanes.</summary>
    /// <param name="values">Initialized prefix of the block.</param>
    /// <param name="lower">Inclusive minimum.</param>
    /// <param name="upper">Inclusive maximum.</param>
    /// <returns>Length of the compacted prefix.</returns>
    private static int Compact(Span<long> values, long lower, long upper)
    {
        var minimum = new Vector<long>(lower);
        var maximum = new Vector<long>(upper);
        var read = 0;
        var write = 0;
        for (; read <= values.Length - Vector<long>.Count; read += Vector<long>.Count)
        {
            var vector = new Vector<long>(values[read..]);
            var mask = Vector.GreaterThanOrEqual(vector, minimum) & Vector.LessThanOrEqual(vector, maximum);
            if (mask == Vector<long>.Zero)
            {
                continue;
            }

            for (var lane = 0; lane < Vector<long>.Count; lane++)
            {
                if (mask[lane] == 0)
                {
                    continue;
                }

                values[write] = vector[lane];
                write++;
            }
        }

        for (; read < values.Length; read++)
        {
            var value = values[read];
            if (value < lower || value > upper)
            {
                continue;
            }

            values[write] = value;
            write++;
        }

        return write;
    }

    /// <summary>Generates and filters one bounded block at a time in source order.</summary>
    /// <param name="lower">Inclusive minimum.</param>
    /// <param name="upper">Inclusive maximum.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Matching series values.</returns>
    private async IAsyncEnumerator<long> ReadBetween(long lower, long upper, CancellationToken token)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (lower > upper || !Within(start))
        {
            yield break;
        }

        var buffer = new long[FilterCapacity];
        var position = (Int128)start;
        var departure = new AsyncWork.Departure(AsyncWork.ScanBatch / FilterCapacity);
        do
        {
            await departure.Visit(token);
            var count = 0;
            do
            {
                buffer[count] = (long)position;
                count++;
                position += step;
            }
            while (count < buffer.Length && Within(position));

            var selected = Compact(buffer.AsSpan(0, count), lower, upper);
            for (var index = 0; index < selected; index++)
            {
                token.ThrowIfCancellationRequested();
                yield return buffer[index];
            }

            token.ThrowIfCancellationRequested();
        }
        while (Within(position));
    }

    /// <summary>Starts each scan with the query pipeline's already-linked cancellation token.</summary>
    /// <param name="series">Generated input.</param>
    /// <param name="lower">Inclusive minimum.</param>
    /// <param name="upper">Inclusive maximum.</param>
    private sealed class BetweenScan(SqlSeries series, long lower, long upper) : IAsyncEnumerable<long>
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerator<long> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            series.ReadBetween(lower, upper, cancellationToken);

        /// <summary>Gets the retained terms as a progression for closed-form reductions.</summary>
        /// <returns>The clamped series.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal SqlSeries Clamp() => series.Clamp(lower, upper);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Streams calendar progressions with timestamp output.</summary>
internal static class SqlTemporalSeries
{
    /// <summary>Recognizes temporal arguments without changing integral series binding.</summary>
    private static readonly Regex Temporal = new(@"\b(?:DATE|TIMESTAMP|INTERVAL)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    /// <summary>Identifies temporal series syntax.</summary>
    /// <param name="arguments">Source arguments.</param>
    /// <returns>Whether temporal binding is required.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Applies(string arguments) => Temporal.IsMatch(arguments);

    /// <summary>Binds three constant temporal arguments.</summary>
    /// <param name="arguments">Source arguments.</param>
    /// <param name="name">Function name.</param>
    /// <param name="alias">Output column alias.</param>
    /// <param name="projection">Projection syntax.</param>
    /// <param name="queries">Bound subqueries.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Projected lazy timestamps.</returns>
    /// <exception cref="FormatException">Invalid arguments or step.</exception>
    internal static SqlResult Bind(string arguments, string name, string alias, Match projection, SqlSubqueries? queries, CancellationToken token)
    {
        const int argumentCount = 3;
        var parts = SqlGrammar.Split(arguments);
        if (parts.Length != argumentCount)
        {
            throw new FormatException("Temporal series require start, stop and interval step.");
        }

        var values = Array.ConvertAll(parts, static part => new SqlExpression<int>(part, []).Bind()(0));
        var source = AsyncEnumerable.Empty<DateTime>();
        if (!values.Contains(null))
        {
            var start = Timestamp(values[0]!);
            var stop = Timestamp(values[1]!);
            if (values[2] is not Interval step)
            {
                throw new FormatException("Temporal series require an interval step.");
            }

            var positive = step.Months > 0 || step.Days > 0 || step.Microseconds > 0;
            var negative = step.Months < 0 || step.Days < 0 || step.Microseconds < 0;
            if (positive == negative)
            {
                throw new FormatException("Temporal series steps must be nonzero with consistent component signs.");
            }

            source = Enumerate(start, stop, step, positive, name == "generate_series", token);
        }

        var columns = new Dictionary<string, Func<DateTime, object?>> { [alias.Length == 0 ? name : alias] = SqlDeclaredReader<DateTime>.Bind(static value => value, "TIMESTAMP") };
        return SqlExtensions.Bind(source, projection, columns, token, queries: queries);
    }

    /// <summary>Promotes dates to midnight timestamps.</summary>
    /// <param name="value">Bound endpoint.</param>
    /// <returns>Timestamp.</returns>
    /// <exception cref="FormatException">The endpoint has an incompatible type.</exception>
    private static DateTime Timestamp(object value) => value switch
    {
        DateOnly date => date.ToDateTime(TimeOnly.MinValue),
        DateTime timestamp => timestamp,
        _ => throw new FormatException("Temporal series endpoints must be dates or timestamps."),
    };

    /// <summary>Advances calendar components lazily, terminating at representable timestamp limits.</summary>
    /// <param name="start">First value.</param>
    /// <param name="stop">Last bound.</param>
    /// <param name="step">Validated interval.</param>
    /// <param name="positive">Ascending progression.</param>
    /// <param name="inclusive">Include a matching endpoint.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Timestamp progression.</returns>
    private static async IAsyncEnumerable<DateTime> Enumerate(
        DateTime start,
        DateTime stop,
        Interval step,
        bool positive,
        bool inclusive,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var current = start;
        while (positive ? current < stop || (inclusive && current == stop) : current > stop || (inclusive && current == stop))
        {
            token.ThrowIfCancellationRequested();
            yield return current;
            if (current == stop)
            {
                yield break;
            }

            if (Next(current, step) is not { } next)
            {
                yield break;
            }

            current = next;
        }
    }

    /// <summary>Advances calendar months and elapsed components within timestamp limits.</summary>
    /// <param name="current">Current timestamp.</param>
    /// <param name="step">Same-sign interval components.</param>
    /// <returns>The next timestamp, or null when it exceeds the representable range.</returns>
    private static DateTime? Next(DateTime current, Interval step)
    {
        const int monthsPerYear = 12;
        const int maximumMonth = 9999 * monthsPerYear;
        var month = ((current.Year - 1) * monthsPerYear) + current.Month - 1L + step.Months;
        if (month is < 0 or >= maximumMonth)
        {
            return null;
        }

        var calendar = current.AddMonths(step.Months);
        var ticks = calendar.Ticks + ((Int128)step.Days * TimeSpan.TicksPerDay) + ((Int128)step.Microseconds * TimeSpan.TicksPerMicrosecond);
        return ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks ? null : new DateTime((long)ticks, current.Kind);
    }
}

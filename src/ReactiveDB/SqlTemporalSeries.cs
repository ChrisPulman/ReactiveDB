// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Streams calendar progressions with timestamp output.</summary>
internal static class SqlTemporalSeries
{
    /// <summary>Default type of a date progression.</summary>
    private const string DefaultType = "TIMESTAMP";

    /// <summary>Recognizes temporal arguments without changing integral series binding.</summary>
    private static readonly Regex Temporal = new(
        @"\b(?:DATE|TIMESTAMP(?:TZ|_S|_MS|_NS)?|INTERVAL)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Identifies temporal series syntax.</summary>
    /// <param name="arguments">Source arguments.</param>
    /// <returns>Whether temporal binding is required.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Applies(string arguments) => Temporal.IsMatch(arguments);

    /// <summary>Binds constant or lateral temporal arguments.</summary>
    /// <param name="arguments">Source arguments.</param>
    /// <param name="name">Function name.</param>
    /// <param name="alias">Output column alias.</param>
    /// <param name="projection">Projection syntax.</param>
    /// <param name="queries">Bound subqueries.</param>
    /// <param name="ordinality">Whether to append source row numbers.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Projected lazy timestamps.</returns>
    /// <exception cref="FormatException">Invalid arguments or step.</exception>
    internal static SqlResult Bind(string arguments, string name, string alias, Match projection, SqlSubqueries? queries, bool ordinality, CancellationToken token)
    {
        const int argumentCount = 3;
        var parts = SqlGrammar.Split(arguments);
        if (parts.Length != argumentCount)
        {
            throw new FormatException("Temporal series require start, stop and interval step.");
        }

        var declaration = DefaultType;
        IAsyncEnumerable<object> source;
        if (queries?.Outer is { } outer)
        {
            var readers = Array.ConvertAll(parts, part => new SqlExpression<int>(part, [], predicate: true) { Outer = outer }.Bind());
            source = new Dependent(readers, name == "generate_series", token);
        }
        else
        {
            var values = Array.ConvertAll(parts, static part => new SqlExpression<int>(part, []).Bind()(0));
            source = Open(values[0], values[1], values[2], name == "generate_series", token, out declaration);
        }

        if (ordinality)
        {
            return SqlOrdinality.Bind(source, name, alias, projection, queries, declaration, token);
        }

        var columns = new Dictionary<string, Func<object, object?>> { [alias.Length == 0 ? name : alias] = SqlDeclaredReader<object>.Bind(static value => value, declaration) };
        return SqlExtensions.Bind(source, projection, columns, token, queries: queries);
    }

    /// <summary>Materializes the scalar list form using the same progression as the table form.</summary>
    /// <param name="values">Start, stop and step.</param>
    /// <param name="inclusive">Whether a reachable stop is included.</param>
    /// <returns>Timestamps in emission order.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    internal static System.Collections.ObjectModel.ReadOnlyCollection<object?> Materialize(object?[] values, bool inclusive)
    {
        if (values.Length != 3)
        {
            throw new FormatException("Temporal series require start, stop and interval step.");
        }

        var (current, stop, step, positive) = Validate(values[0], values[1], values[2]);
        var result = new List<object?>();
        while (Within(current, stop, positive, inclusive))
        {
            result.Add(current);
            if (SqlExtendedTemporal.Compare(current, stop) == 0 || Next(current, step, positive) is not { } next)
            {
                break;
            }

            current = next;
        }

        return result.AsReadOnly();
    }

    /// <summary>Opens one progression after evaluating its current bounds.</summary>
    /// <param name="first">Start endpoint.</param>
    /// <param name="last">Stop endpoint.</param>
    /// <param name="stride">Interval step.</param>
    /// <param name="inclusive">Include a reachable upper bound.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <param name="declaration">Promoted type when known.</param>
    /// <returns>A lazy progression or an empty source if any input is null.</returns>
    internal static IAsyncEnumerable<object> Open(object? first, object? last, object? stride, bool inclusive, CancellationToken token, out string declaration)
    {
        if (first is null || last is null || stride is null)
        {
            declaration = DefaultType;
            return AsyncEnumerable.Empty<object>();
        }

        var (start, stop, step, positive) = Validate(first, last, stride);
        declaration = Declaration(start);
        return Enumerate(start, stop, step, positive, inclusive, token);
    }

    /// <summary>Validates finite endpoints on one timeline and a progressing step.</summary>
    /// <param name="first">Start endpoint.</param>
    /// <param name="last">Stop endpoint.</param>
    /// <param name="stride">Interval step.</param>
    /// <returns>Promoted endpoints, step and direction.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    private static (object Start, object Stop, Interval Step, bool Positive) Validate(object? first, object? last, object? stride)
    {
        var start = Timestamp(first!);
        var stop = Timestamp(last!);
        if (stride is not Interval step)
        {
            throw new FormatException("Temporal series require an interval step.");
        }

        if (SqlExtendedTemporal.Aware(start) != SqlExtendedTemporal.Aware(stop))
        {
            throw new FormatException("Temporal series endpoints must both be zoned or both be unzoned.");
        }

        var positive = step.Months > 0 || step.Days > 0 || step.Microseconds > 0;
        var negative = step.Months < 0 || step.Days < 0 || step.Microseconds < 0;
        if (positive == negative)
        {
            throw new FormatException("Temporal series steps must be nonzero with consistent component signs.");
        }

        return (start, stop, step, positive);
    }

    /// <summary>Names the declared type of the emitted values.</summary>
    /// <param name="start">Promoted first value.</param>
    /// <returns>SQL type name.</returns>
    private static string Declaration(object start) => start switch
    {
        DateTimeOffset or SqlExtendedTemporal { Unit: SqlTemporalUnit.Instant } => "TIMESTAMP WITH TIME ZONE",
        SqlExtendedTemporal { Unit: SqlTemporalUnit.Nanosecond } => "TIMESTAMP_NS",
        SqlExtendedTemporal { Unit: SqlTemporalUnit.Millisecond } => "TIMESTAMP_MS",
        SqlExtendedTemporal { Unit: SqlTemporalUnit.Second } => "TIMESTAMP_S",
        _ => DefaultType,
    };

    /// <summary>Tests whether the current value precedes or reaches the stop.</summary>
    /// <param name="current">Current value.</param>
    /// <param name="stop">Stop value.</param>
    /// <param name="positive">Ascending direction.</param>
    /// <param name="inclusive">Whether stop is included.</param>
    /// <returns>Whether to emit.</returns>
    private static bool Within(object current, object stop, bool positive, bool inclusive)
    {
        var order = SqlExtendedTemporal.Compare(current, stop);
        return (positive ? order < 0 : order > 0) || (inclusive && order == 0);
    }

    /// <summary>Promotes dates to timestamps and rejects infinite or non-calendar endpoints.</summary>
    /// <param name="value">Endpoint.</param>
    /// <returns>Finite timestamp.</returns>
    /// <exception cref="FormatException">Invalid endpoint.</exception>
    private static object Timestamp(object value)
    {
        if (!SqlExtendedTemporal.IsCalendar(value))
        {
            throw new FormatException("Temporal series endpoints must be dates or timestamps.");
        }

        if (value is SqlExtendedTemporal { IsInfinite: true })
        {
            throw new FormatException("Temporal series endpoints must be finite.");
        }

        return value is DateOnly or SqlExtendedTemporal { Unit: SqlTemporalUnit.Date }
            ? SqlExtendedTemporal.Finite(SqlExtendedTemporal.EpochNanoseconds(value), SqlTemporalUnit.Microsecond)
            : value;
    }

    /// <summary>Lazily yields temporal values.</summary>
    /// <param name="start">First value.</param>
    /// <param name="stop">Bound.</param>
    /// <param name="step">Calendar step.</param>
    /// <param name="positive">Ascending direction.</param>
    /// <param name="inclusive">Whether a reachable stop is included.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Series values.</returns>
    private static async IAsyncEnumerable<object> Enumerate(
        object start,
        object stop,
        Interval step,
        bool positive,
        bool inclusive,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var current = start;
        var departure = new AsyncWork.Departure(AsyncWork.ScanBatch);
        while (Within(current, stop, positive, inclusive))
        {
            token.ThrowIfCancellationRequested();
            await departure.Visit(token);
            yield return current;
            if (SqlExtendedTemporal.Compare(current, stop) == 0 || Next(current, step, positive) is not { } next)
            {
                yield break;
            }

            current = next;
        }
    }

    /// <summary>Adds the step with calendar arithmetic and requires progress in the series direction.</summary>
    /// <param name="current">Current value.</param>
    /// <param name="step">Calendar step.</param>
    /// <param name="positive">Ascending direction.</param>
    /// <returns>Next value, or null when it lies beyond the representable range and therefore beyond the stop.</returns>
    /// <exception cref="FormatException">The step did not move the value.</exception>
    private static object? Next(object current, Interval step, bool positive)
    {
        object next;
        try
        {
            next = SqlCalendarMath.Binary(current, step, "+");
        }
        catch (OverflowException)
        {
            return null;
        }

        var order = SqlExtendedTemporal.Compare(next, current);
        if (positive ? order <= 0 : order >= 0)
        {
            throw new FormatException("Temporal series step did not progress.");
        }

        return next;
    }

    /// <summary>Reads the current outer row each time a lateral scan opens.</summary>
    /// <param name="readers">Bound expressions.</param>
    /// <param name="inclusive">Include a reachable stop.</param>
    /// <param name="token">Query cancellation.</param>
    private sealed class Dependent(Func<int, object?>[] readers, bool inclusive, CancellationToken token) : IAsyncEnumerable<object>
    {
        /// <inheritdoc/>
        public IAsyncEnumerator<object> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            token.ThrowIfCancellationRequested();
            cancellationToken.ThrowIfCancellationRequested();
            return Open(readers[0](0), readers[1](0), readers[2](0), inclusive, token, out _).GetAsyncEnumerator(cancellationToken);
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Summarizes columns, first from a part of the rows and then from all of them.</summary>
internal static class ProfileReader
{
    /// <summary>Rows of the first impression.</summary>
    internal const int SampleRows = 10_000;

    /// <summary>Largest number of columns.</summary>
    internal const int MaximumColumns = 200;

    /// <summary>Bars of a small distribution.</summary>
    internal const int SmallBars = 24;

    /// <summary>Bars of a large distribution.</summary>
    internal const int LargeBars = 40;

    /// <summary>Columns that one query summarizes.</summary>
    private const int BatchColumns = 8;

    /// <summary>Rows between two progress reports.</summary>
    private const int Interval = 20_000;

    /// <summary>Different values that are counted for one column.</summary>
    private const int DetailCapacity = 20_000;

    /// <summary>Longest shown value.</summary>
    private const int LongestText = 200;

    /// <summary>Position of the smallest value between the calculated parts of a column.</summary>
    private const int MinimumPart = 2;

    /// <summary>Position of the largest value between the calculated parts of a column.</summary>
    private const int MaximumPart = 3;

    /// <summary>Position of the data type in the engine's summary.</summary>
    private const int TypeField = 0;

    /// <summary>Position of the smallest value.</summary>
    private const int MinimumField = 1;

    /// <summary>Position of the largest value.</summary>
    private const int MaximumField = 2;

    /// <summary>Position of the number of different values.</summary>
    private const int DistinctField = 3;

    /// <summary>Position of the average.</summary>
    private const int AverageField = 4;

    /// <summary>Position of the first of three quartiles.</summary>
    private const int QuartileField = 6;

    /// <summary>Position of the number of rows.</summary>
    private const int RowsField = 9;

    /// <summary>Different values that the engine counts exactly. It estimates larger numbers.</summary>
    private const int ExactValues = 16;

    /// <summary>Summarizes a part of the rows, or all rows that were received.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>One summary for each column.</returns>
    internal static async Task<ColumnSummary[]> ReadSampleAsync(ProfileTarget target, CancellationToken cancellationToken)
    {
        var rows = target.Received?.Rows(cancellationToken) ?? ChartSource.ReadAsync(target.Session, target.SampleSql(SampleRows), cancellationToken);
        var summaries = await DescribeAsync(target, rows, null, cancellationToken).ConfigureAwait(false);
        var isPart = target.IsPart ?? summaries is [{ Rows: >= SampleRows }, ..];
        var isStart = target.Received is not null || !target.IsEngine;
        return isPart ? Array.ConvertAll(summaries, column => column with { IsPart = true, IsStart = isStart }) : summaries;
    }

    /// <summary>Counts all rows.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The number of rows.</returns>
    internal static async Task<long> CountAsync(ProfileTarget target, CancellationToken cancellationToken) =>
        Whole((await FirstAsync(target.Session, target.RowsSql, cancellationToken).ConfigureAwait(false))[0]);

    /// <summary>Summarizes all rows inside the source.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="sample">Summaries of a part of the rows, which keep their distributions and frequent values.</param>
    /// <param name="progress">Receives the finished columns.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>One summary for each column.</returns>
    internal static Task<ColumnSummary[]> ReadAllAsync(ProfileTarget target, ColumnSummary[] sample, IProgress<WorkProgress>? progress, CancellationToken cancellationToken) => target switch
    {
        // A query runs only once this way, and not every query can be a part of another one.
        { Query: { } query } => DescribeAsync(target, ChartSource.ReadAsync(target.Session, query, cancellationToken), progress, cancellationToken),
        { IsEngine: true } => SummarizeAsync(target, sample, cancellationToken),
        _ => CalculateAsync(target, sample, progress, cancellationToken),
    };

    /// <summary>Reads every value of one column.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="index">Position of the column. Two columns of a query can have the same name.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The complete summary with its distribution and its frequent values.</returns>
    internal static async Task<ColumnSummary> ReadColumnAsync(ProfileTarget target, int index, IProgress<WorkProgress>? progress, CancellationToken cancellationToken)
    {
        var column = target.Columns[index];
        var statistics = new ColumnStatistics(column.Name, column.Type, DetailCapacity);
        var place = target.Query is null ? 0 : index;
        var rows = 0L;
        await foreach (var row in ChartSource.ReadAsync(target.Session, target.Query ?? target.ColumnSql(column.Name, 0), cancellationToken).ConfigureAwait(false))
        {
            statistics.Add(row[place]);
            rows++;
            if (rows % Interval == 0)
            {
                progress?.Report(WorkProgress.Rows(rows));
            }
        }

        return statistics.Finish(LargeBars);
    }

    /// <summary>Reads rows and keeps only their statistics.</summary>
    /// <param name="target">Described rows.</param>
    /// <param name="rows">All of them or a part.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>One summary for each column.</returns>
    private static async Task<ColumnSummary[]> DescribeAsync(ProfileTarget target, IAsyncEnumerable<object?[]> rows, IProgress<WorkProgress>? progress, CancellationToken cancellationToken)
    {
        var statistics = new ColumnStatistics[Math.Min(MaximumColumns, target.Columns.Count)];
        for (var index = 0; index < statistics.Length; index++)
        {
            statistics[index] = new(target.Columns[index].Name, target.Columns[index].Type);
        }

        var count = 0L;
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            for (var index = 0; index < statistics.Length; index++)
            {
                statistics[index].Add(index < row.Length ? row[index] : null);
            }

            count++;
            if (count % Interval == 0)
            {
                progress?.Report(WorkProgress.Rows(count));
            }
        }

        return Array.ConvertAll(statistics, static column => column.Finish(SmallBars));
    }

    /// <summary>Uses the summary of the engine and counts the values exactly.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="sample">Summaries of a part of the rows.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>The summaries.</returns>
    private static async Task<ColumnSummary[]> SummarizeAsync(ProfileTarget target, ColumnSummary[] sample, CancellationToken cancellationToken)
    {
        var known = new Dictionary<string, ColumnSummary>(StringComparer.Ordinal);
        foreach (var column in sample)
        {
            known[column.Name] = column;
        }

        // The engine accepts a name with a schema only when the summary is not part of another query.
        await foreach (var row in ChartSource.ReadAsync(target.Session, $"SUMMARIZE SELECT * FROM {target.From}", cancellationToken).ConfigureAwait(false))
        {
            if (Text(row[0]) is { } name && known.TryGetValue(name, out var column))
            {
                known[name] = Summary(column, row.AsSpan(1));
            }
        }

        var counts = await FirstAsync(target.Session, CountSql(target, sample), cancellationToken).ConfigureAwait(false);
        var result = new ColumnSummary[sample.Length];
        for (var index = 0; index < result.Length; index++)
        {
            var column = known[sample[index].Name];
            var filled = Whole(counts[index]);
            result[index] = column with { Filled = filled, Distinct = column.Distinct is { } distinct ? Math.Min(distinct, filled) : null, IsPart = false };
        }

        return result;
    }

    /// <summary>Creates a query that counts the values of each column.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="columns">Columns.</param>
    /// <returns>The query.</returns>
    private static string CountSql(ProfileTarget target, ColumnSummary[] columns)
    {
        var parts = new string[columns.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            parts[index] = $"count({target.Session.Dialect.Column(columns[index].Name)}) AS c{index}";
        }

        return $"SELECT {string.Join(", ", parts)} FROM {target.From}";
    }

    /// <summary>Reads a row of the engine's summary.</summary>
    /// <param name="column">Summary of a part of the rows.</param>
    /// <param name="row">Type, smallest, largest, different values, average, deviation, quartiles and rows.</param>
    /// <returns>The complete summary.</returns>
    private static ColumnSummary Summary(ColumnSummary column, ReadOnlySpan<object?> row)
    {
        var (type, minimum, maximum) = (Text(row[TypeField]), Text(row[MinimumField]), Text(row[MaximumField]));
        var distinct = row[DistinctField] is null ? (long?)null : Whole(row[DistinctField]);
        var isEstimate = distinct > ExactValues;
        if (isEstimate && column is { Distinct: { } counted, IsDistinctEstimate: false })
        {
            // All rows have at least the values that were counted in a part of them.
            distinct = Math.Max(distinct ?? 0, counted);
        }

        var lower = Place(column.Kind, Text(row[QuartileField]));
        var median = Place(column.Kind, Text(row[QuartileField + 1]));
        var upper = Place(column.Kind, Text(row[QuartileField + 1 + 1]));
        return column with
        {
            Type = column.Type.Length == 0 && type is not null ? type : column.Type,
            Rows = Whole(row[RowsField]),
            Distinct = distinct,
            IsDistinctEstimate = isEstimate,
            Minimum = Shown(minimum),
            Maximum = Shown(maximum),
            Average = column.Kind is AxisKind.Number ? Known(Place(AxisKind.Number, Text(row[AverageField]))) : null,
            Quartiles = double.IsNaN(lower + median + upper) ? null : (lower, median, upper),
            IsQuartileEstimate = true,
            Range = Range(Place(column.Kind, minimum), Place(column.Kind, maximum)),
        };
    }

    /// <summary>Summarizes some columns with each query.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="sample">Summaries of a part of the rows.</param>
    /// <param name="progress">Receives the finished columns.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>The summaries.</returns>
    private static async Task<ColumnSummary[]> CalculateAsync(ProfileTarget target, ColumnSummary[] sample, IProgress<WorkProgress>? progress, CancellationToken cancellationToken)
    {
        var result = new List<ColumnSummary>(sample.Length);
        for (var index = 0; index < sample.Length; index += BatchColumns)
        {
            progress?.Report(new($"{index:N0} of {StatusText.Count(sample.Length, "column")}", (double)index / sample.Length));
            var batch = sample.AsSpan(index, Math.Min(BatchColumns, sample.Length - index)).ToArray();
            try
            {
                batch = await CalculateBatchAsync(target, batch, true, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Some types cannot be compared. Only their columns are limited to the number of values.
                for (var position = 0; position < batch.Length; position++)
                {
                    batch[position] = await CalculateOneAsync(target, batch[position], cancellationToken).ConfigureAwait(false);
                }
            }

            foreach (var column in batch)
            {
                result.Add(await DivideAsync(target, column, cancellationToken).ConfigureAwait(false));
                progress?.Report(new($"{result.Count:N0} of {StatusText.Count(sample.Length, "column")}", (double)result.Count / sample.Length));
            }
        }

        return [.. result];
    }

    /// <summary>Finds the quartiles of all rows. The first rows of a table say nothing about them.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="column">Calculated summary.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The summary with quartiles, or without them when the source cannot number its rows.</returns>
    private static async Task<ColumnSummary> DivideAsync(ProfileTarget target, ColumnSummary column, CancellationToken cancellationToken)
    {
        column = column with { Quartiles = null, IsQuartileEstimate = false };
        if (column.Kind is AxisKind.Category || column.Range is null)
        {
            return column;
        }

        // The positions are found with the same calculation that reads the values later.
        var places = new SortedDictionary<long, double>();
        _ = ValueSample.Quartiles(column.Filled, index => places[index] = 0);
        try
        {
            await foreach (var row in ChartSource.ReadAsync(target.Session, target.PlacesSql(column.Name, places.Keys), cancellationToken).ConfigureAwait(false))
            {
                places[Whole(row[1]) - 1] = ChartValue.Place(column.Kind, row[0]);
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return column;
        }

        return column with { Quartiles = ValueSample.Quartiles(column.Filled, index => places[index]) };
    }

    /// <summary>Summarizes one column, or only counts its values when the source cannot compare them.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="column">Summary of a part of the rows.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>The summary.</returns>
    private static async Task<ColumnSummary> CalculateOneAsync(ProfileTarget target, ColumnSummary column, CancellationToken cancellationToken)
    {
        try
        {
            return (await CalculateBatchAsync(target, [column], true, cancellationToken).ConfigureAwait(false))[0];
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return (await CalculateBatchAsync(target, [column], false, cancellationToken).ConfigureAwait(false))[0];
        }
    }

    /// <summary>Summarizes some columns.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="columns">Summaries of a part of the rows.</param>
    /// <param name="canCompare">Whether to compare the values.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The summaries.</returns>
    private static async Task<ColumnSummary[]> CalculateBatchAsync(ProfileTarget target, ColumnSummary[] columns, bool canCompare, CancellationToken cancellationToken)
    {
        var parts = new List<string> { "count(*)" };
        foreach (var column in columns)
        {
            var name = target.Session.Dialect.Column(column.Name);
            var (canOrder, canAdd) = canCompare ? Abilities(target, column) : (false, false);
            parts.Add($"count({name})");
            parts.Add(canCompare ? $"count(DISTINCT {name})" : "NULL");
            parts.Add(canOrder ? $"min({name})" : "NULL");
            parts.Add(canOrder ? $"max({name})" : "NULL");
            parts.Add(canAdd ? $"avg({Real(target.Session, name)})" : "NULL");
        }

        for (var index = 0; index < parts.Count; index++)
        {
            parts[index] = $"{parts[index]} AS c{index}";
        }

        var row = await FirstAsync(target.Session, $"SELECT {string.Join(", ", parts)} FROM {target.From}", cancellationToken).ConfigureAwait(false);
        var result = new ColumnSummary[columns.Length];
        var fields = (parts.Count - 1) / columns.Length;
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = Calculated(columns[index], Whole(row[0]), row.AsSpan(1 + (index * fields), fields));
        }

        return result;
    }

    /// <summary>Reads the calculated values of a column.</summary>
    /// <param name="column">Summary of a part of the rows.</param>
    /// <param name="rows">Number of rows.</param>
    /// <param name="values">Values, different values, smallest, largest and average.</param>
    /// <returns>The complete summary.</returns>
    private static ColumnSummary Calculated(ColumnSummary column, long rows, ReadOnlySpan<object?> values)
    {
        var (filled, distinct, minimum, maximum, average) = (values[0], values[1], values[MinimumPart], values[MaximumPart], values[^1]);
        return column with
        {
            Rows = rows,
            IsPart = false,
            Filled = Whole(filled),
            Distinct = distinct is null ? null : Whole(distinct),
            IsDistinctEstimate = false,
            Minimum = Shown(minimum),
            Maximum = Shown(maximum),
            Average = Known(ChartValue.Number(average)),
            Range = Range(ChartValue.Place(column.Kind, minimum), ChartValue.Place(column.Kind, maximum)),
        };
    }

    /// <summary>Formats a value.</summary>
    /// <param name="value">Value, or null.</param>
    /// <returns>Display text, or null.</returns>
    private static string? Shown(object? value) => value is null ? null : CellText.Format(value, LongestText);

    /// <summary>Checks a number.</summary>
    /// <param name="value">Number, or not a number.</param>
    /// <returns>The number, or null.</returns>
    private static double? Known(double value) => double.IsNaN(value) ? null : value;

    /// <summary>Creates a range.</summary>
    /// <param name="low">Smallest number, or not a number.</param>
    /// <param name="high">Largest number, or not a number.</param>
    /// <returns>The range, or null.</returns>
    private static ChartRange? Range(double low, double high) => double.IsNaN(low + high) ? null : new(low, high);

    /// <summary>Tells what a source can calculate for a column.</summary>
    /// <param name="target">Rows.</param>
    /// <param name="column">Column.</param>
    /// <returns>Whether values have an order and whether they can be added.</returns>
    private static (bool CanOrder, bool CanAdd) Abilities(ProfileTarget target, ColumnSummary column) => target.Column(column.Name).Family switch
    {
        TypeFamily.Integer or TypeFamily.Decimal or TypeFamily.Real => (true, true),
        TypeFamily.Date or TypeFamily.Time or TypeFamily.Timestamp or TypeFamily.Instant or TypeFamily.Text => (true, false),
        TypeFamily.Other => (column.Kind is not AxisKind.Category, column.Kind is AxisKind.Number),
        _ => (false, false),
    };

    /// <summary>Converts a number so that its average keeps the fraction.</summary>
    /// <param name="session">Source.</param>
    /// <param name="name">Quoted column.</param>
    /// <returns>An expression.</returns>
    private static string Real(IDataSession session, string name) => session is ProviderSession server && server.Provider == ProviderDialect.SqlServer ? $"CAST({name} AS float)" : name;

    /// <summary>Reads the first row of a query.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The row.</returns>
    /// <exception cref="InvalidOperationException">The query returned no row.</exception>
    private static async Task<object?[]> FirstAsync(IDataSession session, string sql, CancellationToken cancellationToken)
    {
        object?[]? first = null;
        await foreach (var row in ChartSource.ReadAsync(session, sql, cancellationToken).ConfigureAwait(false))
        {
            first ??= row;
        }

        return first ?? throw new InvalidOperationException("The source returned no summary.");
    }

    /// <summary>Reads a count.</summary>
    /// <param name="value">Number of any type.</param>
    /// <returns>The count.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Whole(object? value) => Convert.ToInt64(value ?? 0L, CultureInfo.InvariantCulture);

    /// <summary>Reads a text.</summary>
    /// <param name="value">Value.</param>
    /// <returns>The text, or null.</returns>
    private static string? Text(object? value) => value is null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);

    /// <summary>Reads a number or a time from text.</summary>
    /// <param name="kind">Kind of the column.</param>
    /// <param name="text">Text.</param>
    /// <returns>A number, seconds since 1970, or not a number.</returns>
    private static double Place(AxisKind kind, string? text) => kind switch
    {
        AxisKind.Number when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
        AxisKind.Time => ChartValue.Seconds(text),
        _ => double.NaN,
    };
}

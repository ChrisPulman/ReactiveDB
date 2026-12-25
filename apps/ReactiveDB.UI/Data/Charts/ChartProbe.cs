// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Learns from the first rows what a column holds.</summary>
/// <param name="name">Column name.</param>
/// <param name="index">Position in the rows.</param>
internal sealed class ChartProbe(string name, int index)
{
    /// <summary>Rows that are examined.</summary>
    internal const int Rows = 2000;

    /// <summary>Columns that are examined. A chart of a wider result offers these.</summary>
    internal const int Columns = 200;

    /// <summary>Smallest number that can be a year.</summary>
    private const double FirstYear = 1000;

    /// <summary>Largest number that can be a year.</summary>
    private const double LastYear = 3000;

    /// <summary>Words for numbers that name a period.</summary>
    private static readonly string[] Periods = ["year", "month", "quarter", "week", "weekday", "day", "hour", "jahr", "monat", "yr", "mon"];

    /// <summary>Words for numbers that cannot be added.</summary>
    private static readonly string[] Levels =
    [
        "temperature", "temp", "price", "rate", "ratio", "percent", "percentage", "average", "avg", "mean", "median",
        "score", "rating", "age", "speed", "humidity", "pressure", "latitude", "longitude",
    ];

    /// <summary>Different values.</summary>
    private readonly HashSet<string> _distinct = [];

    /// <summary>Examined rows with a value.</summary>
    private int _filled;

    /// <summary>Values that are numbers.</summary>
    private int _numbers;

    /// <summary>Values that are points in time.</summary>
    private int _times;

    /// <summary>Longest step that starts at every examined time.</summary>
    private ChartStep _rhythm = ChartStep.Year;

    /// <summary>Length of the longest text.</summary>
    private int _length;

    /// <summary>Whether every number is whole.</summary>
    private bool _whole = true;

    /// <summary>Whether each value is larger than the one before.</summary>
    private bool _rising = true;

    /// <summary>Previous position.</summary>
    private double _last = double.NegativeInfinity;

    /// <summary>Smallest number.</summary>
    private double _minimum = double.PositiveInfinity;

    /// <summary>Largest number.</summary>
    private double _maximum = double.NegativeInfinity;

    /// <summary>Examines the first rows.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="rows">Rows from the start.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The columns.</returns>
    internal static async Task<ChartColumn[]> ReadAsync(string[] names, IAsyncEnumerable<object?[]> rows, CancellationToken cancellationToken)
    {
        var probes = new ChartProbe[Math.Min(names.Length, Columns)];
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (var column = 0; column < probes.Length; column++)
        {
            // Joined tables often have columns with the same name, and settings know only names.
            var name = names[column];
            for (var number = 2; !used.Add(name); number++)
            {
                name = $"{names[column]} ({number})";
            }

            probes[column] = new(name, column);
        }

        var count = 0;
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            for (var column = 0; column < probes.Length && column < row.Length; column++)
            {
                probes[column].Add(row[column]);
            }

            count++;
            if (count == Rows)
            {
                break;
            }
        }

        return Array.ConvertAll(probes, static probe => probe.Finish());
    }

    /// <summary>Examines one value.</summary>
    /// <param name="value">Stored value.</param>
    private void Add(object? value)
    {
        if (value is null)
        {
            return;
        }

        _filled++;
        var text = ChartValue.Name(value);
        _ = _distinct.Add(text);
        _length = Math.Max(_length, text.Length);
        var place = Classify(value);
        _rising &= place > _last;
        _last = place;
    }

    /// <summary>Counts the kind of a value.</summary>
    /// <param name="value">Stored value.</param>
    /// <returns>Its place, or not a number.</returns>
    private double Classify(object value)
    {
        if (ChartValue.IsNumber(value))
        {
            _numbers++;
            var number = ChartValue.Number(value);
            _whole &= double.IsInteger(number);
            _minimum = Math.Min(_minimum, number);
            _maximum = Math.Max(_maximum, number);
            return number;
        }

        var seconds = ChartValue.Seconds(value);
        if (double.IsNaN(seconds))
        {
            return seconds;
        }

        _times++;
        while (_rhythm is not ChartStep.Automatic && Math.Abs(ChartTime.Start(seconds, _rhythm) - seconds) > double.Epsilon)
        {
            _rhythm--;
        }

        return seconds;
    }

    /// <summary>Finds the kind that suits every value.</summary>
    /// <returns>The kind of the axis.</returns>
    private AxisKind FindKind()
    {
        if (_filled == 0)
        {
            return AxisKind.Category;
        }

        return _numbers == _filled ? AxisKind.Number : FindTime();
    }

    /// <summary>Separates times from names.</summary>
    /// <returns>The kind of the axis.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private AxisKind FindTime() => _times == _filled ? AxisKind.Time : AxisKind.Category;

    /// <summary>Describes the column.</summary>
    /// <returns>The description.</returns>
    private ChartColumn Finish()
    {
        var kind = FindKind();
        var isWhole = kind is AxisKind.Number && _whole;
        return new(name, index, kind)
        {
            Distinct = _distinct.Count,
            Filled = _filled,
            Length = _length,
            Magnitude = kind is AxisKind.Number ? Math.Max(Math.Abs(_minimum), Math.Abs(_maximum)) : 0,
            Rhythm = kind is AxisKind.Time && _distinct.Count > 1 ? _rhythm : ChartStep.Automatic,
            IsRising = _rising && _filled > 1 && kind is not AxisKind.Category,
            IsIdentifier = isWhole && IsIdentifier(),
            IsPeriod = isWhole && IsPeriod(),
            IsLevel = kind is AxisKind.Number && IsLevel(),
        };
    }

    /// <summary>Recognizes the names of keys.</summary>
    /// <returns>Whether the column identifies rows.</returns>
    private bool IsIdentifier() =>
        name.Equals("id", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith("_id", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith("Id", StringComparison.Ordinal)
        || name.EndsWith("ID", StringComparison.Ordinal)
        || name.EndsWith("_key", StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognizes the names of numbers that cannot be added.</summary>
    /// <returns>Whether one word of the name is such a number.</returns>
    private bool IsLevel()
    {
        foreach (var level in Levels)
        {
            var start = name.LastIndexOf(level, StringComparison.OrdinalIgnoreCase);
            var end = start + level.Length;
            if (start >= 0 && IsLimit(start) && IsLimit(end))
            {
                return true;
            }
        }

        return false;

        bool IsLimit(int place) => place == 0 || place == name.Length || !char.IsLetter(name[place]) || !char.IsLetter(name[place - 1]) || char.IsUpper(name[place]);
    }

    /// <summary>Recognizes numbers that name a period, such as years.</summary>
    /// <returns>Whether the column is a good axis.</returns>
    private bool IsPeriod()
    {
        foreach (var period in Periods)
        {
            if (name.Equals(period, StringComparison.OrdinalIgnoreCase) || name.EndsWith($"_{period}", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return _minimum >= FirstYear && _maximum <= LastYear && name.Contains("year", StringComparison.OrdinalIgnoreCase);
    }
}

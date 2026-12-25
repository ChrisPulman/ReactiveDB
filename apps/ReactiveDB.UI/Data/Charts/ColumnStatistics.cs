// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Learns about the values of one column in one pass with bounded memory.</summary>
/// <param name="name">Column name.</param>
/// <param name="type">Data type, or empty.</param>
/// <param name="capacity">Number of different values that are counted at the same time.</param>
internal sealed class ColumnStatistics(string name, string type, int capacity = ColumnStatistics.UsualCapacity)
{
    /// <summary>Different values that are counted for each column of a wide result.</summary>
    internal const int UsualCapacity = 1000;

    /// <summary>Listed values.</summary>
    internal const int TopValues = 20;

    /// <summary>Texts that are compared with numbers and dates.</summary>
    private const int CheckedTexts = 10_000;

    /// <summary>Longest text that can be a number.</summary>
    private const int LongestNumber = 40;

    /// <summary>Longest text that is kept for the smallest and the largest value.</summary>
    private const int LongestText = 200;

    /// <summary>Whether the declared type promises dates. SQLite stores them as text.</summary>
    private readonly bool _isDated = new ProfileColumn(name, type).Family is TypeFamily.Date or TypeFamily.Timestamp or TypeFamily.Instant;

    /// <summary>Different values.</summary>
    private readonly DistinctCount _distinct = new();

    /// <summary>Most frequent values.</summary>
    private readonly FrequentValues _frequent = new(capacity);

    /// <summary>The numbers of a first look, or an even sample of more numbers.</summary>
    private readonly ValueSample _sample = new(ProfileReader.SampleRows);

    /// <summary>Distribution of numbers or dates.</summary>
    private RangeCount? _ranges;

    /// <summary>Number of rows.</summary>
    private long _rows;

    /// <summary>Rows with a value.</summary>
    private long _filled;

    /// <summary>Rows with a number.</summary>
    private long _numbers;

    /// <summary>Rows with a date or time.</summary>
    private long _times;

    /// <summary>Texts that were compared.</summary>
    private int _texts;

    /// <summary>Texts that look like a number.</summary>
    private int _textNumbers;

    /// <summary>Texts that look like a date.</summary>
    private int _textTimes;

    /// <summary>Sum of the numbers.</summary>
    private double _sum;

    /// <summary>Smallest value.</summary>
    private object? _minimum;

    /// <summary>Largest value.</summary>
    private object? _maximum;

    /// <summary>Adds the value of a row.</summary>
    /// <param name="value">Value, or null.</param>
    internal void Add(object? value)
    {
        _rows++;
        if (value is null)
        {
            return;
        }

        _filled++;
        var place = Place(value);
        if (double.IsNaN(place))
        {
            AddText(value);
            return;
        }

        _ranges ??= new(_times != 0);
        _ranges.Add(place);
        if (_sample.Count == 0 || place < _sample.Minimum)
        {
            _minimum = value;
        }

        if (_sample.Count == 0 || place > _sample.Maximum)
        {
            _maximum = value;
        }

        _sample.Add(place);
        _sum += place;
        Count(value, place);
        _frequent.Add(ChartValue.Name(value), value);
    }

    /// <summary>Returns the result.</summary>
    /// <param name="bars">Largest number of bars of the distribution.</param>
    /// <returns>The summary.</returns>
    internal ColumnSummary Finish(int bars)
    {
        var kind = Kind();
        var isMeasured = kind is not AxisKind.Category;
        return new(name, type, _rows)
        {
            Kind = kind,
            Sampled = _rows,
            Filled = _filled,
            Distinct = Math.Min(_distinct.Count, _filled),
            IsDistinctEstimate = _distinct.IsEstimate,
            Minimum = Limit(_minimum, kind),
            Maximum = Limit(_maximum, kind),
            Average = kind is AxisKind.Number ? _sum / _filled : null,
            Quartiles = isMeasured ? _sample.Quartiles() : null,
            IsQuartileEstimate = _sample.IsSample,
            Range = isMeasured ? new(_sample.Minimum, _sample.Maximum) : null,
            Top = _frequent.Top(TopValues),
            IsTopEstimate = _frequent.IsEstimate,
            Histogram = isMeasured ? _ranges?.Finish(new(name, 0, kind), bars) : null,
            Likeness = Likeness(),
        };
    }

    /// <summary>Compares two texts, booleans or other values of the same type.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>A negative number when the first one is smaller.</returns>
    private static int Compare(object left, object right) => (left, right) switch
    {
        (string one, string two) => string.CompareOrdinal(one, two),
        (IComparable one, _) when one.GetType() == right.GetType() => one.CompareTo(right),
        _ => 0,
    };

    /// <summary>Finds the kind of all values.</summary>
    /// <returns>Numbers or times when every value is one.</returns>
    private AxisKind Kind() => (_filled != 0, _numbers == _filled, _times == _filled) switch
    {
        (true, true, _) => AxisKind.Number,
        (true, _, true) => AxisKind.Time,
        _ => AxisKind.Category,
    };

    /// <summary>Writes the smallest or the largest value. Numbers or times between other values have no common order, so none of them is one.</summary>
    /// <param name="value">Value, or null.</param>
    /// <param name="kind">Kind of all values.</param>
    /// <returns>The text, or null when there is no such value.</returns>
    private string? Limit(object? value, AxisKind kind) =>
        value is null || (kind is AxisKind.Category && _numbers + _times != 0) ? null : CellText.Format(value, LongestText);

    /// <summary>Tells what the texts look like.</summary>
    /// <returns>Numbers, times, or null.</returns>
    private AxisKind? Likeness() => _texts switch
    {
        0 => null,
        _ when _textNumbers == _texts => AxisKind.Number,
        _ when _textTimes == _texts => AxisKind.Time,
        _ => null,
    };

    /// <summary>Converts a number or a time.</summary>
    /// <param name="value">Value.</param>
    /// <returns>A number, seconds since 1970, or not a number for other values.</returns>
    private double Place(object value)
    {
        if (value is bool || (value is string && !_isDated))
        {
            return double.NaN;
        }

        var number = ChartValue.Number(value);
        if (!double.IsNaN(number))
        {
            _numbers++;
            return _times == 0 ? number : double.NaN;
        }

        var seconds = ChartValue.Seconds(value);
        _times += double.IsNaN(seconds) ? 0 : 1;
        return _numbers == 0 ? seconds : double.NaN;
    }

    /// <summary>Counts a number or a time. A real number cannot tell long numbers apart, so they are compared as text.</summary>
    /// <param name="value">Value.</param>
    /// <param name="place">Its nearest real number.</param>
    private void Count(object value, double place)
    {
        switch (value)
        {
            case long whole:
            {
                _distinct.Add(whole);
                break;
            }

            case DateTime time:
            {
                _distinct.Add(time.Ticks);
                break;
            }

            case decimal number:
            {
                // The same number can have more zeros at the end.
                _distinct.Add(number.ToString("G29", CultureInfo.InvariantCulture));
                break;
            }

            case IConvertible and not ulong:
            {
                _distinct.Add(BitConverter.DoubleToInt64Bits(place));
                break;
            }

            default:
            {
                _distinct.Add(CellText.Format(value, LongestText));
                break;
            }
        }
    }

    /// <summary>Adds a value that is not a number or a time.</summary>
    /// <param name="value">Value.</param>
    private void AddText(object value)
    {
        var text = value as string ?? CellText.Format(value, LongestText);
        _distinct.Add(text);
        _frequent.Add(ChartValue.Name(value), value);
        if (value is string or bool or Guid)
        {
            Widen(value);
        }

        if (value is string && _texts < CheckedTexts)
        {
            Inspect(text);
        }
    }

    /// <summary>Compares a value with the smallest and the largest one.</summary>
    /// <param name="value">Text, boolean or identifier.</param>
    private void Widen(object value)
    {
        _minimum = _minimum is null || Compare(value, _minimum) < 0 ? value : _minimum;
        _maximum = _maximum is null || Compare(value, _maximum) > 0 ? value : _maximum;
    }

    /// <summary>Compares a text with numbers and dates.</summary>
    /// <param name="text">Text.</param>
    private void Inspect(string text)
    {
        _texts++;
        _textNumbers += text.Length <= LongestNumber && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? 1 : 0;
        _textTimes += double.IsNaN(ChartValue.Seconds(text)) ? 0 : 1;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Converts source rows to the types of the destination and names the first value that does not fit.</summary>
internal sealed class RowConverter
{
    /// <summary>Longest value repeated in a message.</summary>
    private const int ShownLength = 60;

    /// <summary>Date shown in messages.</summary>
    private static readonly DateOnly Example = new(2026, 1, 31);

    /// <summary>Converted columns.</summary>
    private readonly ImportColumn[] _columns;

    /// <summary>Forms of the destination columns.</summary>
    private readonly ColumnFormat[] _formats;

    /// <summary>Whether each column refuses missing values.</summary>
    private readonly bool[] _required;

    /// <summary>How dates and numbers are written in text.</summary>
    private readonly CultureInfo _culture;

    /// <summary>Whether the rows come from a file, where text can stand for a value of another type.</summary>
    private readonly bool _isFile;

    /// <summary>Initializes a new instance of the <see cref="RowConverter"/> class.</summary>
    /// <param name="plan">Import.</param>
    internal RowConverter(ImportPlan plan)
    {
        _columns = plan.Included;
        _culture = plan.Culture;
        _isFile = plan.Rows.Table is null;
        _formats = new ColumnFormat[_columns.Length];
        _required = new bool[_columns.Length];
        var provider = TransferSource.ProviderOf(plan.Session);
        for (var index = 0; index < _columns.Length; index++)
        {
            _formats[index] = ColumnFormats.For(provider, _columns[index].Type);
            _required[index] = plan.Table is null ? _columns[index].IsKey : plan.Table.Column(_columns[index].Name) is { Required: true, IsIdentity: false };
        }
    }

    /// <summary>Gets the names of the destination columns.</summary>
    internal string[] Names => Array.ConvertAll(_columns, static column => column.Name);

    /// <summary>Gets the runtime types of the converted values.</summary>
    internal Type[] Types => Array.ConvertAll(_formats, static format => format.Storage);

    /// <summary>Converts a row.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="values">Receives the converted values.</param>
    /// <returns>The first problem, or null when every value fits.</returns>
    internal ImportProblem? Convert(in RawRow row, object?[] values)
    {
        if (row.Problem is { } reason)
        {
            return new(row.Number, string.Empty, string.Empty, reason);
        }

        for (var index = 0; index < values.Length; index++)
        {
            var parsed = Cell(row, index);
            if (parsed.Error is { } error)
            {
                var text = CellText.Format(row.Values[_columns[index].Position]);
                return new(row.Number, _columns[index].Source, text.Length > ShownLength ? $"{text[..ShownLength]}…" : text, error);
            }

            values[index] = parsed.Value;
        }

        return null;
    }

    /// <summary>Gets the source value of a destination column.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="column">Position among the imported columns.</param>
    /// <returns>Value before the conversion.</returns>
    internal object? Original(in RawRow row, int column)
    {
        var position = _columns[column].Position;
        return position < row.Values.Length ? row.Values[position] : null;
    }

    /// <summary>Converts one value.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="column">Position among the imported columns.</param>
    /// <returns>Converted value or the reason why it does not fit.</returns>
    internal ParsedValue Cell(in RawRow row, int column)
    {
        var value = Original(row, column);
        var format = _formats[column];
        if (value is string text && format.Kind is ValueKind.Date or ValueKind.Timestamp or ValueKind.Instant && !string.IsNullOrWhiteSpace(text) && !ImportCulture.HasDate(text.Trim(), _culture))
        {
            return ParsedValue.Reject($"Enter a date such as {Example.ToString(_culture.DateTimeFormat.ShortDatePattern, _culture)}.");
        }

        var parsed = Convert(value, format);
        return parsed is { Value: null, Error: null } && _required[column] ? ParsedValue.Reject("A value is required.") : parsed;
    }

    /// <summary>Converts a value. The text of a file becomes the type that it looks like in a column with any type.</summary>
    /// <param name="value">Value before the conversion.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>Converted value or the reason why it does not fit.</returns>
    private ParsedValue Convert(object? value, ColumnFormat format) => _isFile && value is string text && format.Kind is ValueKind.Untyped
        ? ValueParser.Parse(text, format, null, _culture)
        : ValueCast.To(value, format, _culture);
}

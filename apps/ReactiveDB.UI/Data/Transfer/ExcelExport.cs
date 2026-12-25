// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Writes Excel workbooks with typed cells. A table that is longer than a worksheet continues on the next one.</summary>
internal sealed class ExcelExport
{
    /// <summary>Most rows of a worksheet.</summary>
    internal const int SheetRows = 1_048_576;

    /// <summary>Most characters of a worksheet name.</summary>
    private const int NameLength = 31;

    /// <summary>Most characters of the name of a table and of its columns.</summary>
    private const int TableNameLength = 255;

    /// <summary>Most worksheets with a table, because each table needs two more parts of the workbook.</summary>
    private const int TableSheets = 1363;

    /// <summary>Most characters of a cell.</summary>
    private const int CellLength = 32_767;

    /// <summary>Most letters of a column of a worksheet.</summary>
    private const int LongestColumn = 3;

    /// <summary>Largest whole number that a cell holds exactly.</summary>
    private const long LargestInteger = 999_999_999_999_999;

    /// <summary>First year that a cell stores as a date.</summary>
    private const int FirstYear = 1901;

    /// <summary>Last day of the calendar of a workbook.</summary>
    private static readonly DateTime _lastDay = DateOnly.MaxValue.ToDateTime(TimeOnly.MinValue);

    /// <summary>First time that a cell, which holds milliseconds, would round to midnight of the next day.</summary>
    private static readonly TimeOnly _dayEnd = new(TimeSpan.TicksPerDay - (TimeSpan.TicksPerMillisecond / 2));

    /// <summary>Whether each worksheet starts with the column names.</summary>
    private readonly bool _hasHeader;

    /// <summary>Whether each worksheet is a table, whose column names are written with its definition.</summary>
    private readonly bool _isTable;

    /// <summary>Number of texts that were shortened.</summary>
    private long _shortened;

    /// <summary>Number of texts whose control characters were replaced.</summary>
    private long _replaced;

    /// <summary>Initializes a new instance of the <see cref="ExcelExport"/> class.</summary>
    /// <param name="hasHeader">Whether each worksheet starts with the column names.</param>
    /// <param name="isTable">Whether each worksheet is a table.</param>
    private ExcelExport(bool hasHeader, bool isTable)
    {
        _hasHeader = hasHeader;
        _isTable = isTable;
    }

    /// <summary>Writes a workbook with a worksheet for each table.</summary>
    /// <param name="tables">Tables.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>A remark about cells that Excel cannot store, or null.</returns>
    internal static async Task<string?> WriteAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var table in tables)
        {
            count += table.Sheets;
        }

        var export = new ExcelExport(options.HasHeader, options is { HasHeader: true, IsTable: true } && count <= TableSheets);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sheets = new List<ExcelWorksheet>();
        var cursors = new List<IAsyncEnumerator<object?[]>>();
        try
        {
            foreach (var table in tables)
            {
                var cursor = table.ReadAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
                cursors.Add(cursor);
                var parts = new RowParts(cursor, SheetRows - (options.HasHeader ? 1 : 0));
                for (var sheet = 0; sheet < table.Sheets; sheet++)
                {
                    sheets.Add(new(UniqueNames.Add(used, SheetName(table.Name), NameLength), export.SheetAsync(table, parts, sheet, cancellationToken))
                    {
                        Table = export._isTable ? new(UniqueNames.Add(names, TableName(table.Name), TableNameLength), export.Titles(table.Names)) : null,
                    });
                }
            }

            await ExcelWorkbook.WriteSheetsTypedAsync(stream, sheets, cancellationToken).ConfigureAwait(false);
            return export.Note();
        }
        finally
        {
            foreach (var cursor in cursors)
            {
                await cursor.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Removes characters that a worksheet name cannot contain.</summary>
    /// <param name="name">Name of the table.</param>
    /// <returns>Name.</returns>
    private static string SheetName(string name)
    {
        var text = string.Concat(name.Split(':', '\\', '/', '?', '*', '[', ']')).Trim(' ', '\'');
        return text.Length == 0 ? "Sheet" : text;
    }

    /// <summary>Turns a name into one that formulas can use. A name such as T1 would mean a cell.</summary>
    /// <param name="name">Name of the table.</param>
    /// <returns>Letters, digits and underscores.</returns>
    private static string TableName(string name)
    {
        var text = string.Create(name.Length, name, static (target, source) =>
        {
            for (var index = 0; index < target.Length; index++)
            {
                target[index] = char.IsLetterOrDigit(source[index]) ? source[index] : '_';
            }
        });
        if (text.Length == 0 || !char.IsLetter(text[0]))
        {
            return $"Table_{text}";
        }

        // Cells are written as T1 and also as R1C1.
        const string digits = "0123456789";
        var letters = text.AsSpan().TrimEnd(digits).Length;
        var isCell = letters < text.Length && letters <= LongestColumn;
        var isPlace = text[0] is 'R' or 'r' or 'C' or 'c' && !text.AsSpan(1).ContainsAnyExcept($"{digits}Cc");
        return isCell || isPlace ? $"{text}_table" : text;
    }

    /// <summary>Reports whether a cell, which holds 15 digits, stores a number without rounding.</summary>
    /// <param name="number">Number.</param>
    /// <returns>Whether nothing is lost.</returns>
    private static bool IsExact(decimal number)
    {
        var digits = Math.Abs(number);
        for (var scale = (int)number.Scale; scale > 0 && digits <= LargestInteger; scale--)
        {
            const int ten = 10;
            digits *= ten;
        }

        return digits <= LargestInteger;
    }

    /// <summary>Reports whether a cell stores a date and time. The last seconds of its calendar would be rounded to a day that it does not have.</summary>
    /// <param name="time">Date and time.</param>
    /// <returns>Whether it becomes a date in the workbook.</returns>
    private static bool IsMoment(DateTime time) => time.Year >= FirstYear && time <= _lastDay;

    /// <summary>Recognizes characters that XML forbids.</summary>
    /// <param name="character">Character.</param>
    /// <returns>Whether it cannot be written.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsForbidden(char character) => character is (< ' ' and not ('\t' or '\n' or '\r')) or '\ufffe' or '\uffff';

    /// <summary>Reads the rows of one worksheet.</summary>
    /// <param name="table">Table.</param>
    /// <param name="parts">Rows of the table divided into worksheets.</param>
    /// <param name="sheet">Position of the worksheet in the table.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Cells.</returns>
    /// <exception cref="RestartException">The table needs more worksheets.</exception>
    private async IAsyncEnumerable<object?[]> SheetAsync(TransferRows table, RowParts parts, int sheet, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (sheet == 0)
        {
            await parts.StartAsync().ConfigureAwait(false);
        }

        if (_hasHeader && !_isTable)
        {
            yield return Array.ConvertAll<string, object?>(table.Names, Text);
        }

        await foreach (var row in parts.NextAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return Array.ConvertAll(row, Cell);
        }

        if (sheet != table.Sheets - 1 || !parts.HasMore)
        {
            yield break;
        }

        var rest = await parts.CountRestAsync(cancellationToken).ConfigureAwait(false);
        var limit = SheetRows - (_hasHeader ? 1 : 0);
        var needed = table.Sheets + (int)((rest + limit - 1) / limit);
        throw new RestartException($"'{table.Name}' has more rows than a worksheet holds.") { Table = table.Index, Change = rows => rows with { Sheets = needed } };
    }

    /// <summary>Keeps values that a cell stores exactly and writes the others as text.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Cell value.</returns>
    private object? Cell(object? value) => RowShape.Normalize(value) switch
    {
        null => null,
        string text => Text(text),
        var native and (bool or int) => native,
        long number and >= -LargestInteger and <= LargestInteger => number,
        double real when double.IsFinite(real) => real,
        float real when float.IsFinite(real) => double.Parse(real.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture),
        decimal number when IsExact(number) => number,
        DateOnly { Year: >= FirstYear } date => date.ToDateTime(TimeOnly.MinValue),
        DateTime time when IsMoment(time) => DateTime.SpecifyKind(time, DateTimeKind.Unspecified),
        DateTimeOffset instant when IsMoment(instant.UtcDateTime) => DateTime.SpecifyKind(instant.UtcDateTime, DateTimeKind.Unspecified),
        TimeOnly time when time < _dayEnd => time,
        var other => Text(ValueCast.Text(other)),
    };

    /// <summary>Writes column names that a table accepts.</summary>
    /// <param name="names">Names.</param>
    /// <returns>Different names that are not blank.</returns>
    private string[] Titles(string[] names)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return Array.ConvertAll(names, name => UniqueNames.Add(used, string.IsNullOrWhiteSpace(name) ? "Column" : Text(name), TableNameLength));
    }

    /// <summary>Shortens text and replaces characters that a workbook cannot hold.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Text for a cell.</returns>
    private string Text(string text)
    {
        var result = text;
        if (result.Length > CellLength)
        {
            _shortened++;
            result = result[..(char.IsHighSurrogate(result[CellLength - 1]) ? CellLength - 1 : CellLength)];
        }

        if (!Array.Exists(result.ToCharArray(), IsForbidden))
        {
            return result;
        }

        _replaced++;
        return string.Create(result.Length, result, static (target, source) =>
        {
            for (var index = 0; index < target.Length; index++)
            {
                target[index] = IsForbidden(source[index]) ? '\ufffd' : source[index];
            }
        });
    }

    /// <summary>Describes cells that were changed.</summary>
    /// <returns>Remark, or null.</returns>
    private string? Note()
    {
        var shortened = _shortened == 0 ? null : $"{StatusText.Count(_shortened, "text")} had more than {CellLength:N0} characters, the most that a cell holds, and lost the rest.";
        var replaced = _replaced == 0 ? null : $"{StatusText.Count(_replaced, "text")} had control characters that a workbook cannot hold. They were replaced.";
        return shortened is null || replaced is null ? shortened ?? replaced : $"{shortened} {replaced}";
    }
}

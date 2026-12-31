// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Applies CSV width recovery and per-record conversion rejection.</summary>
internal static partial class SqlFileCsv
{
    /// <summary>Identifies field failures eligible for record rejection.</summary>
    /// <param name="exception">Conversion failure.</param>
    /// <returns>Whether the error represents invalid input data.</returns>
    internal static bool RecoverableConversion(Exception exception) =>
        exception is FormatException or OverflowException or InvalidCastException or ArgumentException;

    /// <summary>Pads short records or rejects malformed record widths.</summary>
    /// <param name="row">Parsed record.</param>
    /// <param name="width">Declared or discovered width.</param>
    /// <param name="options">Recovery policy.</param>
    /// <param name="position">Logical and physical position in this file.</param>
    /// <returns>The normalized record, or null when skipped.</returns>
    /// <exception cref="FormatException">Width differs and recovery is disabled.</exception>
    private static string?[]? Normalize(string?[] row, int width, SqlFileOptions options, (string File, long Record, long Line) position)
    {
        if (row.Length == width)
        {
            return row;
        }

        if (row.Length < width && options.NullPadding)
        {
            var padded = new string?[width];
            row.CopyTo(padded, 0);
            return padded;
        }

        if (options.IgnoreErrors)
        {
            return null;
        }

        throw WidthFailure(row.Length, width, position.File, position.Record, position.Line);
    }

    /// <summary>Identifies the first missing or extra field.</summary>
    /// <param name="actual">Actual width.</param>
    /// <param name="expected">Required width.</param>
    /// <param name="file">Portable file name.</param>
    /// <param name="record">Logical record.</param>
    /// <param name="line">Physical line.</param>
    /// <returns>The original width exception with context.</returns>
    private static FormatException WidthFailure(int actual, int expected, string file, long record, long line)
    {
        var failure = new FormatException("CSV width differs from the bound schema.");
        var reason = actual < expected ? CsvRejectReason.TooFewFields : CsvRejectReason.TooManyFields;
        FileDiagnostic.CsvError(file, new(record, Math.Min(actual, expected) + 1, reason), line).Attach(failure);
        return failure;
    }

    /// <summary>Converts one normalized record while preserving null fields.</summary>
    /// <param name="row">Parsed record.</param>
    /// <param name="fields">Bound column conversions.</param>
    /// <param name="options">Recovery policy.</param>
    /// <param name="reject">One-based rejection metadata when skipped.</param>
    /// <param name="record">Logical record number.</param>
    /// <param name="file">Portable file identity.</param>
    /// <param name="line">Physical end line.</param>
    /// <returns>Converted fields, or null when rejected.</returns>
    private static object?[]? Project(string?[] row, Field[] fields, SqlFileOptions options, out CsvReject? reject, long record, string file, long line)
    {
        reject = null;
        var normalized = Normalize(row, fields.Length, options, (file, record, line));
        if (normalized is null)
        {
            reject = row.Length > fields.Length
                ? new(record, fields.Length + 1, CsvRejectReason.TooManyFields)
                : new(record, row.Length + 1, CsvRejectReason.TooFewFields);
            return null;
        }

        var values = new object?[fields.Length];
        for (var index = 0; index < values.Length; index++)
        {
            // Padding adds missing fields, which stay null even in a column that keeps its null markers.
            if ((normalized[index] ?? (fields[index].Forced && index < row.Length ? options.NullString : null)) is not { } text)
            {
                continue;
            }

            try
            {
                values[index] = fields[index].Convert(text);
            }
            catch (Exception exception) when (RecoverableConversion(exception))
            {
                reject = new(record, index + 1, CsvRejectReason.Conversion);
                if (!options.IgnoreErrors)
                {
                    FileDiagnostic.CsvError(file, reject.Value, line).Attach(exception);
                    throw;
                }

                return null;
            }
        }

        return values;
    }
}

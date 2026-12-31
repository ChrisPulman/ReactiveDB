// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using Row = System.Collections.Generic.Dictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Converts source values before insertion without relaxing accepted-row constraints.</summary>
internal sealed class SqlCopyRejectInput
{
    /// <summary>Ordered source names.</summary>
    private readonly string[] _targets;

    /// <summary>Target converters.</summary>
    private readonly SqlColumn[] _columns;

    /// <summary>Original source identity.</summary>
    private readonly string _path;

    /// <summary>Shared statement recovery settings.</summary>
    private readonly SqlTransferOptions _options;

    /// <summary>Bounded session recorder.</summary>
    private readonly SqlRejectScan? _scan;

    /// <summary>Physical line at the end of this input record.</summary>
    private long _line;

    /// <summary>Initializes a new instance of the <see cref="SqlCopyRejectInput"/> class.</summary>
    /// <param name="targets">Source names.</param>
    /// <param name="columns">Destination declarations.</param>
    /// <param name="path">Source identity.</param>
    /// <param name="options">Statement settings.</param>
    internal SqlCopyRejectInput(string[] targets, SqlColumn[] columns, string path, SqlTransferOptions options)
    {
        _targets = targets;
        _path = path;
        _options = options;
        _columns = Array.ConvertAll(targets, target => Array.Find(columns, column => SqlQuotedNames.Decode(column.Name).Equals(target, StringComparison.OrdinalIgnoreCase))!);
        var settings = new SqlFileOptions([path], null, false, false, options.Header, false, options.Csv.Delimiter)
        {
            Quote = options.Csv.Quote,
            Escape = options.Csv.Escape,
            NullString = options.Csv.NullString,
        };
        _scan = options.Rejects?.Begin(path, settings, targets, Array.ConvertAll(_columns, static column => (string?)column.TypeName));
        if (_scan is not null)
        {
            _scan.IsJson = options.Format == SqlTransferFormat.Json;
        }
    }

    /// <summary>Gets the portable identity used in error reports.</summary>
    internal string File => _path;

    /// <summary>Projects one complete CSV record.</summary>
    /// <param name="record">Parsed fields.</param>
    /// <param name="number">Logical record.</param>
    /// <param name="line">Physical end line.</param>
    /// <returns>Accepted row or null.</returns>
    /// <exception cref="FormatException">A width mismatch is fatal.</exception>
    internal Row? Csv(string?[] record, long number, long line)
    {
        _line = line;
        if (record.Length != _targets.Length)
        {
            var reason = record.Length < _targets.Length ? CsvRejectReason.TooFewFields : CsvRejectReason.TooManyFields;
            var field = Math.Min(record.Length, _targets.Length) + 1;
            if (!_options.IgnoreErrors)
            {
                var error = new FormatException($"CSV record {number} has {record.Length} fields; COPY expects {_targets.Length}.");
                FileDiagnostic.CsvError(_path, new(number, field, reason), line).Attach(error);
                throw error;
            }

            Reject(number, field, reason);
            return null;
        }

        var row = new Row(_targets.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < _targets.Length; index++)
        {
            row[_targets[index]] = record[index];
        }

        return Convert(row, number);
    }

    /// <summary>Projects one independently validated JSON value.</summary>
    /// <param name="record">JSON text.</param>
    /// <param name="json">Shape decoder.</param>
    /// <param name="number">Logical record.</param>
    /// <param name="line">Physical end line.</param>
    /// <returns>Accepted row or null.</returns>
    internal Row? Json(string record, SqlCopyJsonInput json, long number, long line)
    {
        _line = line;
        Row row;
        try
        {
            row = json.Read(record);
        }
        catch (Exception error) when (SqlFileCsv.RecoverableConversion(error) || error is JsonException)
        {
            new FileDiagnostic("JSON_CONVERSION", _path, number, line, "$").Attach(error);
            if (!_options.IgnoreErrors)
            {
                throw;
            }

            Reject(number, 1, CsvRejectReason.Conversion);
            return null;
        }

        return Convert(row, number);
    }

    /// <summary>Checks scalar conversion while preserving normal insertion constraints.</summary>
    /// <param name="row">Projected input.</param>
    /// <param name="number">Logical record.</param>
    /// <returns>Accepted row or null.</returns>
    private Row? Convert(Row row, long number)
    {
        if (!_options.IgnoreErrors)
        {
            return row;
        }

        for (var index = 0; index < _targets.Length; index++)
        {
            try
            {
                row[_targets[index]] = _columns[index].ConvertValue(row[_targets[index]]);
            }
            catch (Exception error) when (SqlFileCsv.RecoverableConversion(error))
            {
                Reject(number, index + 1, CsvRejectReason.Conversion);
                return null;
            }
        }

        return row;
    }

    /// <summary>Counts rejects and bounds retained diagnostic rows.</summary>
    /// <param name="number">Logical record.</param>
    /// <param name="field">Field position.</param>
    /// <param name="reason">Stable rejection reason.</param>
    private void Reject(long number, int field, CsvRejectReason reason)
    {
        var retain = _options.RejectsLimit == 0 || _options.Rejected < _options.RejectsLimit;
        _scan?.Add(new(number, field, reason), retain, _line);
        _options.Rejected++;
    }
}

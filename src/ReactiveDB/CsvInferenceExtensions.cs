// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Infers CSV column names and scalar conversion types.</summary>
public static partial class CsvQueryExtensions
{
    /// <summary>Reader extensions.</summary>
    /// <param name="reader">Caller-owned input.</param>
    extension(TextReader reader)
    {
        /// <summary>Queries CSV using a bounded dialect and schema sample.</summary>
        /// <param name="sql">Query using read_csv_auto('input').</param>
        /// <param name="cancellationToken">Cancellation request.</param>
        /// <returns>Typed projected records.</returns>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryCsvAutoAsync(string sql, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(reader);
            ArgumentNullException.ThrowIfNull(sql);
            return InferCsv(reader, sql, null, cancellationToken);
        }

        /// <summary>Queries CSV and reports skipped records when SQL enables ignore_errors.</summary>
        /// <param name="sql">Query using read_csv or read_csv_auto over the supplied input.</param>
        /// <param name="onReject">Synchronous observer of redacted diagnostics, limited by rejects_limit. Exceptions stop enumeration.</param>
        /// <param name="cancellationToken">Cancellation request.</param>
        /// <returns>Typed projected records.</returns>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryCsvWithRejectsAsync(string sql, Action<CsvReject> onReject, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(reader);
            ArgumentNullException.ThrowIfNull(sql);
            ArgumentNullException.ThrowIfNull(onReject);
            return InferCsv(reader, sql, onReject, cancellationToken);
        }
    }

    /// <summary>Infers missing settings and converts input records in schema order.</summary>
    /// <param name="reader">Input.</param>
    /// <param name="sql">Query.</param>
    /// <param name="onReject">Optional diagnostic callback.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Query records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> InferCsv(
        TextReader reader,
        string sql,
        Action<CsvReject>? onReject,
        [EnumeratorCancellation] CancellationToken token)
    {
        var masked = Mask(sql);
        var auto = AutoSource.Match(masked);
        var binding = CsvReaderBinding.Parse(sql, auto.Success ? auto : Source.Match(masked));
        var prefix = await Sample(reader, token).ConfigureAwait(false);
        var options = binding.Dialect(Dialect(FirstRecord(prefix), prefix));
        var schema = binding.Columns;
        var header = binding.Header;
        if (schema is null || header is null)
        {
            const int sampleLimit = 65_536;
            var complete = prefix.Length == sampleLimit ? CompleteSample(prefix, options) : prefix;
            using var sampleReader = new StringReader(complete);
            var records = await Csv.ReadAsync(sampleReader, options, token).ToArrayAsync(token).ConfigureAwait(false);
            header ??= HasInferredHeader(records, binding.NullPadding);
            schema ??= InferSchema(records, header.Value, binding.NullPadding);
        }

        var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(schema.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var name in schema.Keys)
        {
            columns.Add(name, row => row[name]);
        }

        using var replay = new CsvAutoReplayReader(prefix, reader);
        var data = ConvertRecords(Csv.ReadAsync(replay, options, token), schema, header.Value, binding, onReject, token);
        await foreach (var row in data.QuerySql(binding.Sql, columns, token).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Processes logical records before filtering, ordering or aggregation.</summary>
    /// <param name="rows">Parsed records.</param>
    /// <param name="schema">Ordered conversion rules.</param>
    /// <param name="header">Skip the first logical record.</param>
    /// <param name="binding">Reader options.</param>
    /// <param name="onReject">Optional diagnostic callback.</param>
    /// <param name="token">Cancellation request.</param>
    /// <returns>Successfully converted records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ConvertRecords(
        IAsyncEnumerable<string?[]> rows,
        Dictionary<string, Func<string, object?>> schema,
        bool header,
        CsvReaderBinding binding,
        Action<CsvReject>? onReject,
        [EnumeratorCancellation] CancellationToken token)
    {
        long number = 0;
        long reports = 0;
        await foreach (var row in rows.WithCancellation(token).ConfigureAwait(false))
        {
            number++;
            if (header && number == 1)
            {
                continue;
            }

            if (ConvertRecord(row, schema, binding, number, out var reject) is { } result)
            {
                yield return result;
            }
            else if (onReject is not null && (binding.RejectsLimit == 0 || reports < binding.RejectsLimit))
            {
                reports++;
                onReject(reject);
                token.ThrowIfCancellationRequested();
            }
        }
    }

    /// <summary>Converts one row and identifies its first invalid field.</summary>
    /// <param name="row">Physical cells.</param>
    /// <param name="schema">Ordered conversion rules.</param>
    /// <param name="binding">Reader options.</param>
    /// <param name="number">Logical row number.</param>
    /// <param name="reject">Redacted diagnostic when conversion fails.</param>
    /// <returns>Converted record or null when skipped.</returns>
    /// <exception cref="FormatException">A record violates the schema in strict mode.</exception>
    private static Dictionary<string, object?>? ConvertRecord(string?[] row, Dictionary<string, Func<string, object?>> schema, CsvReaderBinding binding, long number, out CsvReject reject)
    {
        if (row.Length > schema.Count || (row.Length < schema.Count && !binding.NullPadding))
        {
            if (!binding.IgnoreErrors)
            {
                throw new FormatException("CSV width differs from the bound schema.");
            }

            reject = row.Length > schema.Count
                ? new CsvReject(number, schema.Count + 1, CsvRejectReason.TooManyFields)
                : new CsvReject(number, row.Length + 1, CsvRejectReason.TooFewFields);
            return null;
        }

        var result = new Dictionary<string, object?>(schema.Count, StringComparer.OrdinalIgnoreCase);
        var index = 0;
        foreach (var (name, convert) in schema)
        {
            var value = index < row.Length ? row[index] : null;
            object? cell;
            try
            {
                cell = value is null ? null : convert(value);
            }
            catch (FormatException) when (binding.IgnoreErrors)
            {
                reject = new(number, index + 1, CsvRejectReason.Conversion);
                return null;
            }

            result.Add(name, cell);
            index++;
        }

        reject = default;
        return result;
    }

    /// <summary>Creates ordered converters for sampled records.</summary>
    /// <param name="records">Sample rows.</param>
    /// <param name="header">Whether the first row contains names.</param>
    /// <param name="pad">Include available fields of shorter records.</param>
    /// <returns>Schema.</returns>
    private static Dictionary<string, Func<string, object?>> InferSchema(string?[][] records, bool header, bool pad)
    {
        var schema = new Dictionary<string, Func<string, object?>>(StringComparer.OrdinalIgnoreCase);
        if (records.Length == 0)
        {
            return schema;
        }

        var width = records[0].Length;
        for (var column = 0; column < width; column++)
        {
            var type = InferColumn(records, column, header ? 1 : 0, pad);
            var name = header ? records[0][column] : $"column{column}";
            if (string.IsNullOrWhiteSpace(name) || schema.ContainsKey(name))
            {
                name = $"column{column}";
            }

            var stem = name;
            var suffixLength = 0;
            while (schema.ContainsKey(name))
            {
                suffixLength++;
                string suffix = new('_', suffixLength);
                name = string.Concat(stem, suffix);
            }

            var columnName = name;
            schema.Add(name, value => ConvertInferred(value, type, columnName));
        }

        return schema;
    }

    /// <summary>Detects a header by scalar type disagreement.</summary>
    /// <param name="records">Sample rows.</param>
    /// <param name="pad">Include available fields of shorter records.</param>
    /// <returns>Header presence.</returns>
    private static bool HasInferredHeader(string?[][] records, bool pad)
    {
        if (records.Length < 2 || records[1].Length > records[0].Length || (!pad && records[1].Length < records[0].Length))
        {
            return false;
        }

        for (var column = 0; column < records[1].Length; column++)
        {
            if (records[0][column] is { } first && InferValue(first) is string
                && records[1][column] is { } second && InferValue(second) is not string)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Selects the common sampled column type.</summary>
    /// <param name="records">Sample rows.</param>
    /// <param name="column">Column ordinal.</param>
    /// <param name="start">First data row.</param>
    /// <param name="pad">Include available fields of shorter records.</param>
    /// <returns>Type.</returns>
    private static Type InferColumn(string?[][] records, int column, int start, bool pad)
    {
        Type? selected = null;
        for (var index = start; index < records.Length; index++)
        {
            var row = records[index];
            if ((row.Length == records[0].Length || (pad && row.Length < records[0].Length && column < row.Length)) && row[column] is { } value)
            {
                selected = MergeInferred(selected, InferValue(value).GetType());
            }
        }

        return selected ?? typeof(string);
    }

    /// <summary>Combines scalar type candidates.</summary>
    /// <param name="left">Previous candidate.</param>
    /// <param name="right">Next candidate.</param>
    /// <returns>Common type.</returns>
    private static Type MergeInferred(Type? left, Type right)
    {
        if (left is null || left == right)
        {
            return right;
        }

        return (left == typeof(long) || left == typeof(double)) && (right == typeof(long) || right == typeof(double))
            ? typeof(double)
            : typeof(string);
    }

    /// <summary>Retains only complete logical records from a full sample.</summary>
    /// <param name="prefix">Sample text.</param>
    /// <param name="options">Bound dialect.</param>
    /// <returns>Complete record prefix.</returns>
    private static string CompleteSample(string prefix, CsvOptions options)
    {
        var quote = '\0';
        var end = 0;
        for (var index = 0; index < prefix.Length; index++)
        {
            if (prefix[index] == quote)
            {
                CloseQuote(prefix, ref index, ref quote);
            }
            else if (quote == '\0')
            {
                if (prefix[index] == options.Quote && (index == 0 || prefix.AsSpan(index - 1, 1).ContainsAny(options.Delimiter, '\r', '\n')))
                {
                    quote = prefix[index];
                }
                else if (prefix[index] == '\n')
                {
                    end = index + 1;
                }
            }
        }

        return prefix[..end];
    }

    /// <summary>Converts scalar text using invariant formats.</summary>
    /// <param name="value">Field.</param>
    /// <returns>Scalar or text fallback.</returns>
    private static object InferValue(string value)
    {
        if (bool.TryParse(value, out var boolean))
        {
            return boolean;
        }

        if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
        {
            return integer;
        }

        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        if (TimeOnly.TryParseExact(value, ["HH:mm:ss", "HH:mm:ss.FFFFFFF"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return time;
        }

        return DateTime.TryParseExact(value, ["yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : value;
    }

    /// <summary>Rejects data outside the sampled schema.</summary>
    /// <param name="value">Field.</param>
    /// <param name="type">Sampled type.</param>
    /// <param name="name">Column name reported without the rejected value.</param>
    /// <returns>Converted scalar.</returns>
    /// <exception cref="FormatException">The field does not fit the inferred schema.</exception>
    private static object ConvertInferred(string value, Type type, string name)
    {
        if (type == typeof(string))
        {
            return value;
        }

        if (type == typeof(double))
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : throw Mismatch(type, name);
        }

        var result = InferValue(value);
        return result.GetType() == type ? result : throw Mismatch(type, name);
    }

    /// <summary>Creates the schema mismatch diagnostic for a value seen after sampling.</summary>
    /// <param name="type">Sampled type.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The diagnostic.</returns>
    private static FormatException Mismatch(Type type, string name) =>
        new($"CSV value in column '{name}' does not match the inferred {type.Name} schema.");
}

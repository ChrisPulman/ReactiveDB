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
        var sample = await CsvAutoReplayReader.Sample(reader, token).ConfigureAwait(false);
        var prefix = sample.Text;
        var options = DetectDialect(prefix, out _, binding);
        var schema = binding.Columns;
        var header = binding.Header;
        if (schema is null || header is null)
        {
            const int sampleLimit = 65_536;
            var complete = prefix.Length == sampleLimit ? CompleteSample(prefix, options) : prefix;
            using var sampleReader = new CsvAutoReplayReader((complete, sample.Error), TextReader.Null);
            var records = await Csv.ReadAsync(sampleReader, options, token).ToArrayAsync(token).ConfigureAwait(false);
            header ??= HasInferredHeader(records, binding.NullPadding);
            schema ??= InferSchema(records, header.Value, binding.NullPadding);
        }

        var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(schema.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var name in schema.Keys)
        {
            columns.Add(name, row => row[name]);
        }

        using var replay = new CsvAutoReplayReader(sample, reader);
        await foreach (var row in ConvertRecords().QuerySql(binding.Sql, columns, token).ConfigureAwait(false))
        {
            yield return row;
        }

        // InferCsv has already linked the method and enumeration tokens for this reader.
        async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ConvertRecords()
        {
            long number = 0;
            long reports = 0;
            await foreach (var row in Csv.ReadAsync(replay, options, token).ConfigureAwait(false))
            {
                number++;
                if (header.Value && number == 1)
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

    /// <summary>Counts separators in one pass over the first logical record.</summary>
    /// <param name="sample">Bounded sample.</param>
    /// <param name="length">First record length without the terminator.</param>
    /// <param name="binding">Optional SQL dialect overrides.</param>
    /// <returns>Effective dialect.</returns>
    /// <exception cref="NotSupportedException">The first record exceeds the sample limit.</exception>
    private static CsvOptions DetectDialect(string sample, out int length, CsvReaderBinding? binding = null)
    {
        const int sampleLimit = 65_536;
        const string candidates = ",;\t|";
        const int candidateCount = 4;
        Span<int> counts = stackalloc int[candidateCount];
        counts.Clear();
        length = ScanRecord(sample, binding, candidates, counts);
        if (length == sampleLimit)
        {
            throw new NotSupportedException("CSV first record exceeds detection sample.");
        }

        var delimiter = binding?.Separator ?? candidates[MostFrequent(counts)];
        var mark = binding?.Quote ?? FindQuote(sample, delimiter);
        return CsvOptions.FromSql(delimiter, mark, binding?.NullText ?? string.Empty, binding?.Escape ?? mark);
    }

    /// <summary>Scans a logical record without copying its contents.</summary>
    /// <param name="sample">Sample text.</param>
    /// <param name="binding">Optional SQL reader settings.</param>
    /// <param name="candidates">Possible separators.</param>
    /// <param name="counts">Separator frequencies.</param>
    /// <returns>Record length.</returns>
    private static int ScanRecord(string sample, CsvReaderBinding? binding, ReadOnlySpan<char> candidates, Span<int> counts)
    {
        var quote = '\0';
        int length;
        for (length = 0; length < sample.Length; length++)
        {
            var character = sample[length];
            if (quote != '\0')
            {
                AdvanceCsvQuote(sample, ref length, ref quote, binding?.Escape ?? quote);
            }
            else if (StartsCsvQuote(sample, length, binding))
            {
                quote = character;
            }
            else if (character is '\n' or '\r')
            {
                break;
            }
            else if (candidates.IndexOf(character) is >= 0 and var index)
            {
                counts[index]++;
            }
        }

        return length;
    }

    /// <summary>Returns the earliest most frequent delimiter candidate.</summary>
    /// <param name="counts">Counts in preference order.</param>
    /// <returns>Winning index.</returns>
    private static int MostFrequent(ReadOnlySpan<int> counts)
    {
        var best = 0;
        for (var index = 1; index < counts.Length; index++)
        {
            if (counts[index] > counts[best])
            {
                best = index;
            }
        }

        return best;
    }

    /// <summary>Recognizes a quote at a possible field boundary during detection.</summary>
    /// <param name="text">Sample text.</param>
    /// <param name="index">Character position.</param>
    /// <param name="binding">Explicit reader settings.</param>
    /// <returns>Whether this character can open a quoted field.</returns>
    private static bool StartsCsvQuote(string text, int index, CsvReaderBinding? binding) =>
        (binding?.Quote is { } quote ? text[index] == quote : text[index] is '"' or '\'')
        && (index == 0 || (binding?.Separator is { } separator ? text[index - 1] == separator : ",;\t|".AsSpan().Contains(text[index - 1])));

    /// <summary>Consumes an escaped character or closes the active quoted field.</summary>
    /// <param name="text">Sample text.</param>
    /// <param name="index">Character position, advanced over escapes.</param>
    /// <param name="quote">Active quote, cleared when closed.</param>
    /// <param name="escape">Configured escape.</param>
    private static void AdvanceCsvQuote(string text, ref int index, ref char quote, char escape)
    {
        var character = text[index];
        if (character == escape && index + 1 < text.Length && (text[index + 1] == quote || (escape != quote && text[index + 1] == escape)))
        {
            index++;
        }
        else if (character == quote)
        {
            quote = '\0';
        }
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
            if (quote != '\0')
            {
                AdvanceCsvQuote(prefix, ref index, ref quote, options.Escape);
            }
            else if (prefix[index] == options.Quote && (index == 0 || prefix.AsSpan(index - 1, 1).ContainsAny(options.Delimiter, '\r', '\n')))
            {
                quote = prefix[index];
            }
            else if (prefix[index] is '\n' or '\r')
            {
                end = index + 1;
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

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
            return InferCsv(reader, sql, cancellationToken);
        }
    }

    /// <summary>Samples complete records and delegates to the explicit schema query.</summary>
    /// <param name="reader">Input.</param>
    /// <param name="sql">Query.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Query records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> InferCsv(
        TextReader reader,
        string sql,
        [EnumeratorCancellation] CancellationToken token)
    {
        var prefix = await Sample(reader, token).ConfigureAwait(false);
        var options = Dialect(FirstRecord(prefix), prefix);
        const int sampleLimit = 65_536;
        var complete = prefix.Length == sampleLimit ? CompleteSample(prefix) : prefix;
        using var sampleReader = new StringReader(complete);
        var records = await Csv.ReadAsync(sampleReader, options, token).ToArrayAsync(token).ConfigureAwait(false);
        var header = HasInferredHeader(records);
        var schema = InferSchema(records, header);
        if (header)
        {
            await using var writer = new StringWriter(CultureInfo.InvariantCulture);
            var names = new List<string?>(schema.Keys).ToArray();
            await Csv.WriteAsync(Header(names), writer, options, token).ConfigureAwait(false);
            var firstLength = FirstRecord(prefix).Length;
            prefix = writer.ToString() + prefix[Math.Min(firstLength + 1, prefix.Length)..];
        }

        using var replay = new CsvAutoReplayReader(prefix, reader);
        await foreach (var row in replay.QueryCsvAutoAsync(sql, schema, token).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Creates ordered converters for sampled records.</summary>
    /// <param name="records">Sample rows.</param>
    /// <param name="header">Whether the first row contains names.</param>
    /// <returns>Schema.</returns>
    private static Dictionary<string, Func<string, object?>> InferSchema(string?[][] records, bool header)
    {
        var schema = new Dictionary<string, Func<string, object?>>(StringComparer.OrdinalIgnoreCase);
        if (records.Length == 0)
        {
            return schema;
        }

        var width = records[0].Length;
        for (var column = 0; column < width; column++)
        {
            var type = InferColumn(records, column, header ? 1 : 0);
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
    /// <returns>Header presence.</returns>
    private static bool HasInferredHeader(string?[][] records)
    {
        if (records.Length < 2 || records[1].Length != records[0].Length)
        {
            return false;
        }

        for (var column = 0; column < records[0].Length; column++)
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
    /// <returns>Type.</returns>
    private static Type InferColumn(string?[][] records, int column, int start)
    {
        Type? selected = null;
        for (var index = start; index < records.Length; index++)
        {
            var row = records[index];
            if (row.Length == records[0].Length && row[column] is { } value)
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
    /// <returns>Complete record prefix.</returns>
    private static string CompleteSample(string prefix)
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
                if (StartsQuote(prefix, index))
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

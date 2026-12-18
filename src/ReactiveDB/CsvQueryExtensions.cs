// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Queries a caller-owned CSV reader with an explicit conversion schema.</summary>
public static partial class CsvQueryExtensions
{
    /// <summary>Matches an unquoted source function.</summary>
    private static readonly Regex Source = new(@"\bFROM\s+read_csv\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Matches the automatic source function.</summary>
    private static readonly Regex AutoSource = new(@"\bFROM\s+read_csv_auto\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Extension members for a caller-owned reader.</summary>
    /// <param name="reader">Input reader.</param>
    extension(TextReader reader)
    {
        /// <summary>Queries header-bearing CSV. Only read_csv('input') binds to the supplied reader.</summary>
        /// <param name="sql">SELECT statement.</param>
        /// <param name="options">CSV dialect.</param>
        /// <param name="schema">Column converters. Null fields bypass conversion.</param>
        /// <param name="cancellationToken">Query cancellation.</param>
        /// <returns>Projected query rows.</returns>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryCsvAsync(
            string sql,
            CsvOptions options,
            IReadOnlyDictionary<string, Func<string, object?>> schema,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(reader);
            ArgumentNullException.ThrowIfNull(sql);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(schema);
            var conversions = new Dictionary<string, Func<string, object?>>(StringComparer.OrdinalIgnoreCase);
            var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, convert) in schema)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(name);
                ArgumentNullException.ThrowIfNull(convert);
                conversions.Add(name, convert);
                columns.Add(name, row => row[name]);
            }

            var bound = Bind(sql);
            return Rows(cancellationToken).QuerySql(bound, columns, cancellationToken);

            async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows([EnumeratorCancellation] CancellationToken token)
            {
                await foreach (var row in CsvDictionaries.ReadAsync(reader, options, token).ConfigureAwait(false))
                {
                    var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (name, convert) in conversions)
                    {
                        if (!row.TryGetValue(name, out var value))
                        {
                            throw new FormatException($"CSV header is missing column '{name}'.");
                        }

                        result.Add(name, value is null ? null : convert(value));
                    }

                    yield return result;
                }
            }
        }

        /// <summary>Detects a bounded CSV dialect and queries records using explicit typed converters.</summary>
        /// <param name="sql">Query containing read_csv_auto('input').</param>
        /// <param name="schema">Ordered column names and converters.</param>
        /// <param name="cancellationToken">Cancellation request.</param>
        /// <returns>Projected rows.</returns>
        /// <exception cref="FormatException">Unsupported binding.</exception>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryCsvAutoAsync(
            string sql,
            IReadOnlyDictionary<string, Func<string, object?>> schema,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(reader);
            ArgumentNullException.ThrowIfNull(sql);
            ArgumentNullException.ThrowIfNull(schema);
            foreach (var (name, converter) in schema)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(name);
                ArgumentNullException.ThrowIfNull(converter);
            }

            var auto = Mask(sql);
            var match = AutoSource.Match(auto);
            if (!match.Success)
            {
                throw new FormatException("Automatic CSV queries require FROM read_csv_auto('input').");
            }

            var function = sql.IndexOf("read_csv_auto", match.Index, StringComparison.OrdinalIgnoreCase);
            var bound = sql.Remove(function, "read_csv_auto".Length).Insert(function, "read_csv");
            _ = Bind(bound);
            return Detect(reader, bound, schema, cancellationToken);
        }
    }

    /// <summary>Samples and replays the input.</summary>
    /// <param name="reader">Input.</param>
    /// <param name="bound">Bound query.</param>
    /// <param name="schema">Converters.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Query rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Detect(
        TextReader reader,
        string bound,
        IReadOnlyDictionary<string, Func<string, object?>> schema,
        [EnumeratorCancellation] CancellationToken token)
    {
        var prefix = await Sample(reader, token).ConfigureAwait(false);
        var first = FirstRecord(prefix);
        var options = Dialect(first, prefix);
        using var headerReader = new StringReader(first);
        var records = await Csv.ReadAsync(headerReader, options, token).ToArrayAsync(token).ConfigureAwait(false);
        var names = new List<string?>(schema.Keys).ToArray();
        if (records.Length != 0 && !records[0].AsSpan().SequenceEqual(names))
        {
            await using var headerWriter = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            await Csv.WriteAsync(Header(names), headerWriter, options, token).ConfigureAwait(false);
            prefix = headerWriter.ToString() + prefix;
        }

        using var replay = new CsvAutoReplayReader(prefix, reader);
        await foreach (var row in replay.QueryCsvAsync(bound, options, schema, token).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Reads a bounded sample.</summary>
    /// <param name="reader">Input.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Sample text.</returns>
    private static async Task<string> Sample(TextReader reader, CancellationToken token)
    {
        const int sampleLimit = 65_536;
        var sample = ArrayPool<char>.Shared.Rent(sampleLimit);
        try
        {
            var count = 0;
            while (count < sampleLimit)
            {
                var read = await reader.ReadAsync(sample.AsMemory(count, sampleLimit - count), token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                count += read;
            }

            return new(sample, 0, count);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(sample);
        }
    }

    /// <summary>Extracts the first complete logical record.</summary>
    /// <param name="sample">Bounded text.</param>
    /// <returns>First record.</returns>
    /// <exception cref="NotSupportedException">Record exceeds sample.</exception>
    private static string FirstRecord(string sample)
    {
        const int sampleLimit = 65_536;
        var quote = '\0';
        for (var index = 0; index < sample.Length; index++)
        {
            var character = sample[index];
            if (character == quote)
            {
                CloseQuote(sample, ref index, ref quote);
            }
            else if (quote == '\0')
            {
                if (StartsQuote(sample, index))
                {
                    quote = character;
                }
                else if (character == '\n')
                {
                    return sample[..index];
                }
            }
        }

        return sample.Length == sampleLimit ? throw new NotSupportedException("CSV first record exceeds detection sample.") : sample;
    }

    /// <summary>Detects supported delimiter and quote characters.</summary>
    /// <param name="first">First logical record.</param>
    /// <param name="sample">Sampled records.</param>
    /// <returns>Detected dialect.</returns>
    private static CsvOptions Dialect(string first, string sample)
    {
        var delimiter = ',';
        var maximum = 0;
        foreach (var candidate in new[] { ',', ';', '\t', '|' })
        {
            var fields = CountSeparators(first, candidate);
            if (fields <= maximum)
            {
                continue;
            }

            maximum = fields;
            delimiter = candidate;
        }

        return new(delimiter, FindQuote(sample, delimiter));
    }

    /// <summary>Finds quoting at field boundaries.</summary>
    /// <param name="sample">Sampled input.</param>
    /// <param name="delimiter">Detected separator.</param>
    /// <returns>Quote character.</returns>
    private static char FindQuote(string sample, char delimiter)
    {
        var boundary = true;
        foreach (var character in sample)
        {
            if (boundary && character is '"' or '\'')
            {
                return character;
            }

            boundary = character == delimiter || character is '\n' or '\r';
        }

        return '"';
    }

    /// <summary>Consumes a doubled escape or closes the current quoted field.</summary>
    /// <param name="text">Input.</param>
    /// <param name="index">Current position, advanced over an escaped quote.</param>
    /// <param name="quote">Active quoting character.</param>
    private static void CloseQuote(string text, ref int index, ref char quote)
    {
        if (index + 1 < text.Length && text[index + 1] == quote)
        {
            index++;
            return;
        }

        quote = '\0';
    }

    /// <summary>Recognizes quotes only at supported field boundaries.</summary>
    /// <param name="text">Record text.</param>
    /// <param name="index">Character position.</param>
    /// <returns>Whether a quoted field begins here.</returns>
    private static bool StartsQuote(string text, int index) =>
        text[index] is '"' or '\'' && (index == 0 || ",;\t|".AsSpan().Contains(text[index - 1]));

    /// <summary>Counts separators outside quotes.</summary>
    /// <param name="text">Record.</param>
    /// <param name="separator">Candidate.</param>
    /// <returns>Separator count.</returns>
    private static int CountSeparators(string text, char separator)
    {
        var count = 0;
        var quote = '\0';
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character == quote)
            {
                CloseQuote(text, ref index, ref quote);
                continue;
            }

            if (quote != '\0')
            {
                continue;
            }

            if (StartsQuote(text, index))
            {
                quote = character;
            }
            else if (character == separator)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Yields a synthetic header.</summary>
    /// <param name="names">Column names.</param>
    /// <returns>Header row.</returns>
    private static async IAsyncEnumerable<string?[]> Header(string?[] names)
    {
        yield return names;
        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <summary>Binds the sole supported table function outside quoted SQL tokens.</summary>
    /// <param name="sql">Query text.</param>
    /// <returns>Query using the supplied stream.</returns>
    /// <exception cref="FormatException">Unsupported source binding.</exception>
    private static string Bind(string sql)
    {
        var match = Source.Match(Mask(sql));
        if (!match.Success)
        {
            throw new FormatException("CSV query requires FROM read_csv('input').");
        }

        var end = sql.IndexOf(')', match.Index + match.Length);
        if (end < 0 || !sql.AsSpan(match.Index + match.Length, end - match.Index - match.Length).Trim().SequenceEqual("'input'"))
        {
            throw new FormatException("CSV queries accept only the supplied input reader.");
        }

        return string.Concat(sql.AsSpan(0, match.Index), "FROM input", sql.AsSpan(end + 1));
    }

    /// <summary>Hides quoted SQL tokens while preserving offsets.</summary>
    /// <param name="sql">Input SQL.</param>
    /// <returns>Masked SQL.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Mask(string sql) => string.Create(sql.Length, sql, static (masked, text) =>
    {
        text.AsSpan().CopyTo(masked);
        for (var index = 0; index < masked.Length; index++)
        {
            if (text[index] is '\'' or '"')
            {
                Hide(masked, text, ref index);
            }
        }
    });

    /// <summary>Masks one quoted token.</summary>
    /// <param name="masked">Output span.</param>
    /// <param name="text">Original SQL.</param>
    /// <param name="index">Token position.</param>
    private static void Hide(Span<char> masked, string text, ref int index)
    {
        var quote = text[index];
        masked[index] = ' ';
        index++;
        for (; index < masked.Length; index++)
        {
            masked[index] = ' ';
            if (text[index] != quote)
            {
                continue;
            }

            if (index + 1 >= masked.Length || text[index + 1] != quote)
            {
                break;
            }

            index++;
            masked[index] = ' ';
        }
    }
}

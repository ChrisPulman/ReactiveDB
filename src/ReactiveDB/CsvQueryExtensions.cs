// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Queries a caller-owned CSV reader with an explicit conversion schema.</summary>
public static class CsvQueryExtensions
{
    /// <summary>Matches an unquoted source function.</summary>
    private static readonly Regex Source = new(@"\bFROM\s+read_csv\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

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

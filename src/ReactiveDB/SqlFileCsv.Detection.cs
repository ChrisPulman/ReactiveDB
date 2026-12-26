// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Detects the CSV settings that a query does not name.</summary>
internal static partial class SqlFileCsv
{
    /// <summary>Characters in a full detection sample.</summary>
    private const int DetectionCharacters = 65_536;

    /// <summary>Selects the best delimiter, quote, escape and header for one sample.</summary>
    /// <param name="sample">First characters of the file.</param>
    /// <param name="options">Query settings, which restrict the candidates.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Complete settings. The defaults remain when no candidate can read the sample.</returns>
    /// <exception cref="FormatException">The sample does not contain a complete record.</exception>
    private static SqlFileOptions Detect(string sample, SqlFileOptions options, CancellationToken token)
    {
        SqlFileOptions? best = null;
        var record = default((int Consistent, int Quoted, int Width));
        List<string?[]> records = [];
        var isTruncated = false;
        foreach (var candidate in Candidates(sample, options))
        {
            token.ThrowIfCancellationRequested();
            if (Parse(sample, candidate, out var quoted) is not { } rows)
            {
                continue;
            }

            if (rows.Count == 0)
            {
                isTruncated |= sample.Length == DetectionCharacters;
                continue;
            }

            // Only a higher score replaces an earlier candidate, so the candidate order decides ties.
            var score = Score(rows, quoted, options);
            if (best is null || score.CompareTo(record) > 0)
            {
                (best, record, records) = (candidate, score, rows);
            }
        }

        if (best is not null)
        {
            return options.HasHeader ? best : best with { Header = IsHeader(records, options) };
        }

        return isTruncated
            ? throw new FormatException("CSV detection found no complete record in the first 65536 characters. Specify the dialect and the header.")
            : options;
    }

    /// <summary>Lists the possible dialects in order of preference.</summary>
    /// <param name="sample">First characters of the file.</param>
    /// <param name="options">Query settings, which restrict the candidates.</param>
    /// <returns>Candidate settings.</returns>
    private static IEnumerable<SqlFileOptions> Candidates(string sample, SqlFileOptions options)
    {
        // A character that is absent from the sample gives the same records as the preferred one.
        char[] detected = sample.Contains('\'') ? ['"', '\''] : ['"'];
        var quotes = options.HasQuote ? [options.Quote] : detected;
        char?[] escapes = options.Escape is null && sample.Contains('\\') ? [null, '\\'] : [options.Escape];
        foreach (var delimiter in options.HasDelimiter ? [options.Delimiter] : ",;\t|".ToCharArray())
        {
            foreach (var quote in quotes)
            {
                foreach (var escape in escapes)
                {
                    yield return options with { Delimiter = delimiter, Quote = quote, Escape = escape };
                }
            }
        }
    }

    /// <summary>Reads the complete records of a sample after the skipped records.</summary>
    /// <param name="sample">First characters of the file.</param>
    /// <param name="options">Candidate settings.</param>
    /// <param name="quoted">Number of quoted fields.</param>
    /// <returns>Records, or null when the candidate cannot read the sample.</returns>
    private static List<string?[]>? Parse(string sample, SqlFileOptions options, out int quoted)
    {
        quoted = 0;
        var rows = new List<string?[]>();
        try
        {
            var parser = new Csv.Parser(Dialect(options));
            foreach (var character in sample)
            {
                if (parser.Push(character) is { } row)
                {
                    rows.Add(row);
                }
            }

            // The last record of a full sample can continue after it.
            if (sample.Length < DetectionCharacters && parser.Finish() is { } last)
            {
                rows.Add(last);
            }

            quoted = parser.QuotedFields;
        }
        catch (FormatException)
        {
            return null;
        }

        rows.RemoveRange(0, Math.Min(options.Skip, rows.Count));
        return rows;
    }

    /// <summary>Scores consistent widths, then quoted fields, then the number of columns.</summary>
    /// <param name="rows">Records of one candidate.</param>
    /// <param name="quoted">Number of quoted fields.</param>
    /// <param name="options">Query settings, which can declare the width.</param>
    /// <returns>Comparable score. Higher values are better.</returns>
    private static (int Consistent, int Quoted, int Width) Score(List<string?[]> rows, int quoted, SqlFileOptions options)
    {
        const int majority = 2;
        var expected = Expected(options).Length;
        var width = expected == 0 ? rows[0].Length : expected;
        var filled = 0;
        var consistent = 0;
        foreach (var row in rows)
        {
            filled += row is [null or ""] ? 0 : 1;
            consistent += row.Length == width ? 1 : 0;
        }

        // A few matching records can be chance. Then a delimiter that never splits the first record is the better choice.
        if (consistent * majority <= filled)
        {
            return (0, quoted, 0);
        }

        // One column is consistent for any unused delimiter, so it never wins against several columns.
        return width > 1 ? (consistent, quoted, width) : (0, quoted, width);
    }

    /// <summary>Gets the names that the query declares.</summary>
    /// <param name="options">Query settings.</param>
    /// <returns>Ordered names, or none when the file supplies them.</returns>
    private static string[] Expected(SqlFileOptions options) => options.Columns is null ? options.Names ?? [] : [.. options.Columns.Keys];

    /// <summary>Checks for the expected names, or for text above values of another type.</summary>
    /// <param name="rows">Records of the selected dialect.</param>
    /// <param name="options">Query settings.</param>
    /// <returns>Whether the first record is a header.</returns>
    private static bool IsHeader(List<string?[]> rows, SqlFileOptions options)
    {
        var first = rows[0];
        if (first.AsSpan().SequenceEqual(Expected(options), StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        var values = new TypeSample(options, new bool[first.Length]);
        for (var index = 1; index < rows.Count; index++)
        {
            // The reader reports a record with another width, or applies the recovery options to it.
            if (rows[index].Length == first.Length)
            {
                _ = values.Observe(rows[index]);
            }
        }

        return HasTextAbove(first, values.Resolve(), options);
    }

    /// <summary>Checks for a text field above values of another type.</summary>
    /// <param name="first">First record.</param>
    /// <param name="types">Types of the other records.</param>
    /// <param name="options">Query settings.</param>
    /// <returns>Whether at least one column has a name instead of a value.</returns>
    private static bool HasTextAbove(string?[] first, string?[] types, SqlFileOptions options)
    {
        var names = new TypeSample(options, new bool[first.Length]);
        _ = names.Observe(first);
        var kinds = names.Resolve();
        for (var index = 0; index < first.Length; index++)
        {
            if (first[index] is not null && kinds[index] == Varchar && types[index] != Varchar)
            {
                return true;
            }
        }

        return false;
    }
}

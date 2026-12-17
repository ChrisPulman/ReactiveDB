// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Opt-in CSV header mapping with ordinal, unique, nonempty column names.</summary>
public static class CsvDictionaries
{
    /// <summary>Reads dictionaries using the first record as column names and requiring matching row widths.</summary>
    /// <param name="reader">Input left open.</param>
    /// <param name="options">CSV dialect.</param>
    /// <param name="cancellationToken">Cancellation request.</param>
    /// <returns>Independent dictionaries in input order; an empty input produces no rows.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, string?>> ReadAsync(TextReader reader, CsvOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(options);
        return ParseAsync(reader, options, cancellationToken);
    }

    /// <summary>Writes an explicit ordered header followed by dictionaries with exactly those ordinal keys.</summary>
    /// <param name="rows">Input dictionaries.</param>
    /// <param name="headers">Ordered column names, copied before writing.</param>
    /// <param name="writer">Output left open.</param>
    /// <param name="options">CSV dialect.</param>
    /// <param name="cancellationToken">Cancellation request.</param>
    /// <returns>Data record count excluding the header.</returns>
    public static async ValueTask<long> WriteAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, string?>> rows,
        IReadOnlyList<string> headers,
        TextWriter writer,
        CsvOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(options);
        var copy = new string[headers.Count];
        for (var index = 0; index < copy.Length; index++)
        {
            copy[index] = headers[index];
        }

        var names = Validate(copy);
        return await Csv.WriteAsync(Records(), writer, options, cancellationToken).ConfigureAwait(false) - 1;

        async IAsyncEnumerable<string?[]> Records()
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return names;
            await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                ArgumentNullException.ThrowIfNull(row);
                var ordinal = new Dictionary<string, string?>(row, StringComparer.Ordinal);
                if (ordinal.Count != names.Length)
                {
                    throw new FormatException("CSV dictionary width differs from its header.");
                }

                var values = new string?[names.Length];
                for (var index = 0; index < names.Length; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!ordinal.TryGetValue(names[index], out values[index]))
                    {
                        throw new FormatException("CSV dictionary is missing a header key.");
                    }
                }

                yield return values;
            }
        }
    }

    /// <summary>Maps validated CSV input.</summary>
    /// <param name="reader">Input.</param>
    /// <param name="options">Dialect.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Mapped rows.</returns>
    /// <exception cref="FormatException">Widths differ.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, string?>> ParseAsync(
        TextReader reader,
        CsvOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var cursor = Csv.ReadAsync(reader, options, cancellationToken).GetAsyncEnumerator(cancellationToken);
        if (!await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            yield break;
        }

        var headers = Validate(cursor.Current);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = cursor.Current;
            if (values.Length != headers.Length)
            {
                throw new FormatException("CSV record width differs from its header.");
            }

            var row = new Dictionary<string, string?>(StringComparer.Ordinal);
            for (var index = 0; index < headers.Length; index++)
            {
                row.Add(headers[index], values[index]);
            }

            yield return row;
        }
    }

    /// <summary>Validates and copies header names.</summary>
    /// <param name="headers">Parsed header.</param>
    /// <returns>Validated names.</returns>
    /// <exception cref="ArgumentException">No headers.</exception>
    /// <exception cref="FormatException">Invalid names.</exception>
    private static string[] Validate(string?[] headers)
    {
        if (headers.Length == 0)
        {
            throw new ArgumentException("CSV needs at least one header.", nameof(headers));
        }

        var names = new string[headers.Length];
        var unique = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < headers.Length; index++)
        {
            var name = headers[index];
            if (string.IsNullOrEmpty(name) || !unique.Add(name))
            {
                throw new FormatException("CSV headers must be nonempty and unique using ordinal comparison.");
            }

            names[index] = name;
        }

        return names;
    }
}

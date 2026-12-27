// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Preserves explicitly declared schemas when adapting managed dictionary readers.</summary>
public static class SqlManagedRecords
{
    /// <summary>Captures an ordered schema and binds an independently replayable decoder.</summary>
    /// <param name="columns">Nonempty ordered SQL declarations.</param>
    /// <param name="read">Decoder owning and disposing its input streams.</param>
    /// <returns>A reader suitable for explicit host registration.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">Column identities are invalid.</exception>
    /// <exception cref="FormatException">A SQL declaration is unsupported.</exception>
    public static SqlFileReader Create(IReadOnlyDictionary<string, string> columns, Func<SqlFileReaderContext, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> read)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(read);
        if (columns.Count == 0)
        {
            throw new ArgumentException("Managed SQL columns must be nonempty and distinct ignoring case.", nameof(columns));
        }

        var names = new string[columns.Count];
        var types = new string?[columns.Count];
        var conversions = new SqlColumn[columns.Count];
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var index = 0;
        foreach (var column in columns)
        {
            if (string.IsNullOrWhiteSpace(column.Key) || !seen.Add(column.Key))
            {
                throw new ArgumentException("Managed SQL columns must be nonempty and distinct ignoring case.", nameof(columns));
            }

            names[index] = column.Key;
            types[index] = SqlLogicalType.Parse(column.Value).Name;
            conversions[index] = new($"value {types[index]!.Replace("\"", string.Empty, StringComparison.Ordinal)}", [], []);
            index++;
        }

        return (context, token) => ValueTask.FromResult(new SqlFileTable((string[])names.Clone(), (string?[])types.Clone(), Rows(read(context, token), names, conversions, token)));
    }

    /// <summary>Checks decoder schema identities before query binding.</summary>
    /// <param name="names">Names in result order.</param>
    /// <param name="types">SQL declarations.</param>
    /// <exception cref="FormatException">The layout is invalid.</exception>
    internal static void ValidateLayout(string[] names, string?[] types)
    {
        if (names.Length == 0 || names.Length != types.Length)
        {
            throw new FormatException("Managed SQL schemas require matching nonempty column declarations.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
            {
                throw new FormatException("Managed SQL column names must be distinct ignoring case.");
            }
        }
    }

    /// <summary>Rejects schema drift instead of silently dropping or manufacturing fields.</summary>
    /// <param name="records">Decoded records.</param>
    /// <param name="names">Expected field names.</param>
    /// <param name="conversions">Bound SQL conversions.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Schema-ordered rows.</returns>
    /// <exception cref="FormatException">A record differs from its declared layout.</exception>
    private static async IAsyncEnumerable<object?[]> Rows(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records,
        string[] names,
        SqlColumn[] conversions,
        [EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var record in records.WithCancellation(token).ConfigureAwait(false))
        {
            if (record.Count != names.Length)
            {
                throw new FormatException("Managed SQL record does not match the declared column layout.");
            }

            var values = new object?[names.Length];
            for (var index = 0; index < names.Length; index++)
            {
                if (!record.TryGetValue(names[index], out values[index]))
                {
                    throw new FormatException($"Managed SQL record is missing declared column '{names[index]}'.");
                }

                values[index] = conversions[index].ConvertValue(values[index]);
            }

            yield return values;
        }
    }
}

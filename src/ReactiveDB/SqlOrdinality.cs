// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Appends source positions before relational operators run.</summary>
internal static class SqlOrdinality
{
    /// <summary>Rejects column lists longer than the source schema.</summary>
    /// <param name="alias">Column list.</param>
    /// <param name="ordinality">Whether a position column is present.</param>
    /// <exception cref="FormatException">Invalid column aliases.</exception>
    internal static void Validate(string alias, bool ordinality)
    {
        if (!ordinality)
        {
            if (alias.Contains(','))
            {
                throw new FormatException("Invalid series column aliases.");
            }

            return;
        }

        var names = alias.Split(',', StringSplitOptions.TrimEntries);
        const int maximumColumns = 2;
        var ordinalName = names.Length > 1 ? names[1] : "ordinality";
        if (names.Length > maximumColumns || names[0].Equals(ordinalName, StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Invalid series column aliases.");
        }
    }

    /// <summary>Binds values and their one-based source positions.</summary>
    /// <typeparam name="T">Source value type.</typeparam>
    /// <param name="source">Source progression.</param>
    /// <param name="name">Default value column.</param>
    /// <param name="alias">Optional positional column aliases.</param>
    /// <param name="projection">Relational syntax.</param>
    /// <param name="queries">Bound subqueries.</param>
    /// <param name="type">Declared value type.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Projected source.</returns>
    internal static SqlResult Bind<T>(IAsyncEnumerable<T> source, string name, string alias, Match projection, SqlSubqueries? queries, string? type, CancellationToken token)
    {
        var names = alias.Split(',', StringSplitOptions.TrimEntries);
        var valueName = alias.Length == 0 ? name : names[0];
        var ordinalName = names.Length > 1 ? names[1] : "ordinality";
        var columns = new Dictionary<string, Func<(T Value, long Position), object?>>
        {
            [valueName] = SqlDeclaredReader<(T Value, long Position)>.Bind(static row => row.Value, type),
            [ordinalName] = SqlDeclaredReader<(T Value, long Position)>.Bind(static row => row.Position, "BIGINT"),
        };
        return SqlExtensions.Bind(Enumerate(source, token), projection, columns, token, queries: queries);
    }

    /// <summary>Numbers the unfiltered progression.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <param name="source">Unfiltered values.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Values with positions.</returns>
    internal static async IAsyncEnumerable<(T Value, long Position)> Enumerate<T>(IAsyncEnumerable<T> source, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        long position = 0;
        var cursor = source.GetAsyncEnumerator(token);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                position = checked(position + 1);
                yield return (cursor.Current, position);
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
    }
}

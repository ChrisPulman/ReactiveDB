// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Appends source positions to arbitrary relation schemas.</summary>
internal static class SqlSourceOrdinality
{
    /// <summary>Default position column.</summary>
    private const string Position = "ordinality";

    /// <summary>Appends a one-based BIGINT position before relational processing.</summary>
    /// <param name="source">Unfiltered source relation.</param>
    /// <param name="token">Query cancellation.</param>
    /// <param name="columns">Optional positional aliases.</param>
    /// <returns>A streaming relation with its position column last.</returns>
    /// <exception cref="FormatException">Invalid aliases or conflicting output names.</exception>
    internal static SqlResult Append(SqlResult source, CancellationToken token, string columns = "")
    {
        if (source.Rows is SqlDeferred pending)
        {
            return pending.Then(result => Append(result, token, columns));
        }

        var names = new string[source.Names.Length + 1];
        source.Names.CopyTo(names, 0);
        names[^1] = Position;
        if (columns.Length != 0)
        {
            var aliases = SqlGrammar.Split(columns);
            if (aliases.Length > names.Length)
            {
                throw new FormatException("Too many column aliases for the numbered source.");
            }

            for (var index = 0; index < aliases.Length; index++)
            {
                names[index] = SqlIdentifier.Decode(aliases[index]);
            }
        }

        var ordinals = new Dictionary<string, int>(names.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            if (!ordinals.TryAdd(names[index], index))
            {
                throw new FormatException("Numbered source columns must have unique names.");
            }
        }

        return new(names, Stream(source, ordinals, token));
    }

    /// <summary>Copies each source row into storage sharing the output name index.</summary>
    /// <param name="source">Unfiltered source relation.</param>
    /// <param name="ordinals">Shared output column positions.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Rows with their source positions.</returns>
    private static async IAsyncEnumerable<Row> Stream(
        SqlResult source,
        Dictionary<string, int> ordinals,
        [EnumeratorCancellation] CancellationToken token)
    {
        long position = 0;
        var cursor = source.Rows.GetAsyncEnumerator(token);
        try
        {
            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var row = cursor.Current;
                var values = new object?[source.Names.Length + 1];
                for (var index = 0; index < source.Names.Length; index++)
                {
                    _ = row.TryGetValue(source.Names[index], out values[index]);
                }

                position = checked(position + 1);
                values[^1] = position;
                yield return new SqlOutputRow(ordinals, values);
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
    }
}

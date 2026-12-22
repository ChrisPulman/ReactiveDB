// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Reconciles file schemas and streams their rows in file order.</summary>
internal static class SqlFileUnion
{
    /// <summary>Combines inputs by matching positions or by case-insensitive column name.</summary>
    /// <param name="inputs">Files in traversal order.</param>
    /// <param name="unionByName">Whether to add and pad columns by name.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>A unified schema and lazily concatenated rows.</returns>
    /// <exception cref="ArgumentNullException">The input array is null.</exception>
    /// <exception cref="FormatException">File schemas are invalid or incompatible.</exception>
    internal static SqlFileData Combine(SqlFileData[] inputs, bool unionByName, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        token.ThrowIfCancellationRequested();
        if (inputs.Length == 0)
        {
            throw new FormatException("A file scan requires at least one input.");
        }

        var names = new List<string>();
        var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < inputs.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            AddNames(inputs[index], names, positions, unionByName, index == 0);
        }

        var resultNames = names.ToArray();
        var types = new string?[resultNames.Length];
        var assigned = new bool[resultNames.Length];
        foreach (var input in inputs)
        {
            token.ThrowIfCancellationRequested();
            MergeTypes(input, positions, types, assigned);
        }

        var sources = new Source[inputs.Length];
        for (var index = 0; index < inputs.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            sources[index] = Bind(inputs[index], positions, types);
        }

        return new(resultNames, types, Read(sources, resultNames.Length, token));
    }

    /// <summary>Validates one schema and extends the shared ordered name list.</summary>
    /// <param name="input">Input schema.</param>
    /// <param name="names">Shared ordered names.</param>
    /// <param name="positions">Shared name lookup.</param>
    /// <param name="byName">Whether new names are allowed.</param>
    /// <param name="first">Whether this is the first input schema.</param>
    /// <exception cref="FormatException">Names or widths are inconsistent.</exception>
    private static void AddNames(SqlFileData input, List<string> names, Dictionary<string, int> positions, bool byName, bool first)
    {
        if (input.Names.Length != input.Types.Length)
        {
            throw new FormatException("File schema names and types have different widths.");
        }

        if (!first && !byName && input.Names.Length != names.Count)
        {
            throw new FormatException("File schemas have different columns.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < input.Names.Length; index++)
        {
            var name = input.Names[index];
            if (string.IsNullOrEmpty(name) || !seen.Add(name))
            {
                throw new FormatException("File column names must be nonempty and unique.");
            }

            CheckPosition(first, byName, names, index, name);

            if (positions.TryAdd(name, names.Count))
            {
                names.Add(name);
            }
        }
    }

    /// <summary>Validates a positional column name for strict schema matching.</summary>
    /// <param name="first">Whether the first schema is being read.</param>
    /// <param name="byName">Whether reordering is allowed.</param>
    /// <param name="names">Previously observed output names.</param>
    /// <param name="index">Current column position.</param>
    /// <param name="name">Current input name.</param>
    /// <exception cref="FormatException">The input name differs from the expected position.</exception>
    private static void CheckPosition(bool first, bool byName, List<string> names, int index, string name)
    {
        if (!first && !byName && !names[index].Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("File schemas have different column order or names.");
        }
    }

    /// <summary>Resolves each observed column's common type without reading rows.</summary>
    /// <param name="input">Input schema.</param>
    /// <param name="positions">Output column lookup.</param>
    /// <param name="types">Accumulated declarations.</param>
    /// <param name="assigned">Previously observed columns.</param>
    /// <exception cref="FormatException">Known declarations cannot be reconciled.</exception>
    private static void MergeTypes(SqlFileData input, Dictionary<string, int> positions, string?[] types, bool[] assigned)
    {
        for (var index = 0; index < input.Names.Length; index++)
        {
            var position = positions[input.Names[index]];
            var next = input.Types[index];
            if (!assigned[position])
            {
                types[position] = next;
                assigned[position] = true;
                continue;
            }

            var previous = types[position];
            var common = SqlSetType.Common(previous, next);
            if (common is null && previous is not null && next is not null)
            {
                throw new FormatException("File column types are incompatible.");
            }

            types[position] = common;
        }
    }

    /// <summary>Maps a file's columns to output ordinals and prepares required conversions.</summary>
    /// <param name="input">Input data.</param>
    /// <param name="positions">Output column lookup.</param>
    /// <param name="types">Resolved output types.</param>
    /// <returns>A bound input stream.</returns>
    private static Source Bind(SqlFileData input, Dictionary<string, int> positions, string?[] types)
    {
        var ordinals = new int[input.Names.Length];
        var conversions = new Func<object, object?>?[ordinals.Length];
        var identity = ordinals.Length == types.Length;
        for (var index = 0; index < ordinals.Length; index++)
        {
            var output = positions[input.Names[index]];
            ordinals[index] = output;
            identity &= output == index;
            var source = input.Types[index];
            var target = types[output];
            if (source is null || target is null || source == "NULL" || source.Equals(target, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            conversions[index] = SqlSetType.Converter(target);
            identity = false;
        }

        return new(input.Rows, ordinals, conversions, identity);
    }

    /// <summary>Enumerates each input in order, converting values and padding missing columns.</summary>
    /// <param name="sources">Bound streams and mappings.</param>
    /// <param name="width">Unified row width.</param>
    /// <param name="token">Combined cancellation.</param>
    /// <returns>Unified rows.</returns>
    /// <exception cref="FormatException">An input row has an invalid width.</exception>
    private static async IAsyncEnumerable<object?[]> Read(Source[] sources, int width, [EnumeratorCancellation] CancellationToken token)
    {
        foreach (var source in sources)
        {
            token.ThrowIfCancellationRequested();
            await using var cursor = source.Rows.GetAsyncEnumerator(token);
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var hasRow = await cursor.MoveNextAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!hasRow)
                {
                    break;
                }

                var row = cursor.Current;
                if (row.Length != source.Ordinals.Length)
                {
                    throw new FormatException("File row width does not match its schema.");
                }

                if (source.Identity)
                {
                    yield return row;
                    continue;
                }

                var output = new object?[width];
                for (var index = 0; index < row.Length; index++)
                {
                    token.ThrowIfCancellationRequested();
                    output[source.Ordinals[index]] = SqlSetPlan.ConvertCell(row[index], source.Conversions[index]);
                }

                yield return output;
            }
        }
    }

    /// <summary>One stream with prebound output positions and conversions.</summary>
    /// <param name="Rows">File rows.</param>
    /// <param name="Ordinals">Output position for each input column.</param>
    /// <param name="Conversions">Optional conversions for each input column.</param>
    /// <param name="Identity">Whether rows already match the output layout and types.</param>
    private sealed record Source(IAsyncEnumerable<object?[]> Rows, int[] Ordinals, Func<object, object?>?[] Conversions, bool Identity);
}

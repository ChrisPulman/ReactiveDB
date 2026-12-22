// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Discovers a bounded JSON schema and replays sampled records.</summary>
internal static class SqlFileJson
{
    /// <summary>Maximum number of records used for schema discovery.</summary>
    private const int SampleSize = 128;

    /// <summary>Maximum bytes retained for one JSON object.</summary>
    private const int MaximumObjectBytes = 1024 * 1024;

    /// <summary>Reads array or successive object records without owning the input stream.</summary>
    /// <param name="stream">Caller-owned readable input.</param>
    /// <param name="token">Discovery and enumeration cancellation.</param>
    /// <param name="schemaOnly">Whether to close the discovery cursor without replaying records.</param>
    /// <param name="newlineDelimited">Whether each line must contain a single object.</param>
    /// <returns>The frozen schema and a single-pass row stream.</returns>
    internal static async ValueTask<SqlFileData> ReadAsync(Stream stream, CancellationToken token, bool schemaOnly = false, bool newlineDelimited = false)
    {
        var cursor = new JsonObjectStream(MaximumObjectBytes, newlineDelimited).Read(stream, token).GetAsyncEnumerator(token);
        var transferred = false;
        try
        {
            var sample = new List<IReadOnlyDictionary<string, object?>>();
            var columns = new Dictionary<string, JsonAutoColumn>(StringComparer.OrdinalIgnoreCase);
            while (sample.Count < SampleSize && await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                var row = JsonRecord.Parse(cursor.Current);
                sample.Add(row);
                foreach (var pair in row)
                {
                    ref var column = ref CollectionsMarshal.GetValueRefOrAddDefault(columns, pair.Key, out _);
                    column ??= new(pair.Key);
                    column.Observe(pair.Value);
                }
            }

            var names = new string[columns.Count];
            var readers = new JsonAutoColumn[columns.Count];
            columns.Keys.CopyTo(names, 0);
            columns.Values.CopyTo(readers, 0);
            var types = Types(sample, readers);
            if (schemaOnly)
            {
                return new(names, types, AsyncEnumerable.Empty<object?[]>());
            }

            transferred = true;
            return new(names, types, Rows(sample, readers, columns, cursor, token));
        }
        finally
        {
            if (!transferred)
            {
                await cursor.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Infers declarations after applying the frozen column conversions.</summary>
    /// <param name="sample">Buffered prefix.</param>
    /// <param name="columns">Frozen conversion readers.</param>
    /// <returns>SQL types in column order.</returns>
    private static string?[] Types(List<IReadOnlyDictionary<string, object?>> sample, JsonAutoColumn[] columns)
    {
        var result = new string?[columns.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            SqlInferredType inferred = default;
            var observed = false;
            var json = false;
            foreach (var row in sample)
            {
                var value = columns[index].Read(row);
                if (value is JsonElement)
                {
                    json = true;
                }
                else
                {
                    inferred.Observe(value, 0);
                }

                observed |= value is not null;
            }

            result[index] = observed && !json ? inferred.Declaration() : "JSON";
        }

        return result;
    }

    /// <summary>Replays the prefix then streams the remaining records under the frozen schema.</summary>
    /// <param name="sample">Buffered prefix.</param>
    /// <param name="columns">Column conversions.</param>
    /// <param name="schema">Frozen column names.</param>
    /// <param name="cursor">Remaining JSON objects.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Materialized rows.</returns>
    /// <exception cref="JsonException">A row contains a field outside the sampled schema.</exception>
    private static async IAsyncEnumerable<object?[]> Rows(
        List<IReadOnlyDictionary<string, object?>> sample,
        JsonAutoColumn[] columns,
        Dictionary<string, JsonAutoColumn> schema,
        IAsyncEnumerator<string> cursor,
        [EnumeratorCancellation] CancellationToken token)
    {
        try
        {
            foreach (var row in sample)
            {
                token.ThrowIfCancellationRequested();
                yield return Convert(row, columns);
            }

            while (await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var row = JsonRecord.Parse(cursor.Current);
                foreach (var name in row.Keys)
                {
                    if (!schema.ContainsKey(name))
                    {
                        throw new JsonException($"input:$.{name}: unexpected field outside the sampled schema.");
                    }
                }

                yield return Convert(row, columns);
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Materializes an ordered row with null for missing fields.</summary>
    /// <param name="row">Parsed object.</param>
    /// <param name="columns">Frozen column readers.</param>
    /// <returns>Converted values.</returns>
    private static object?[] Convert(IReadOnlyDictionary<string, object?> row, JsonAutoColumn[] columns)
    {
        var values = new object?[columns.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            values[index] = columns[index].Read(row);
        }

        return values;
    }
}

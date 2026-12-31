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

    /// <summary>Default settings for stream readers.</summary>
    private static readonly SqlFileOptions Defaults = new([], null, false, false, false, false, ',');

    /// <summary>Discovers the schema of a chosen number of records without retaining them.</summary>
    /// <param name="stream">Caller-owned readable input.</param>
    /// <param name="sampleSize">Positive number of records, or minus one for the entire input.</param>
    /// <param name="newlineDelimited">Whether each line must contain a single object.</param>
    /// <param name="settings">Bound reader settings.</param>
    /// <param name="token">Discovery cancellation.</param>
    /// <returns>The frozen schema with its conversions and without rows.</returns>
    internal static async ValueTask<SqlFileData> DiscoverAsync(Stream stream, int sampleSize, bool newlineDelimited, SqlFileOptions settings, CancellationToken token)
    {
        var columns = new Dictionary<string, JsonAutoColumn>(StringComparer.OrdinalIgnoreCase);
        long count = 0;
        var scanner = new JsonObjectStream(settings.MaximumObjectSize, newlineDelimited, settings.MaximumDepth);
        await using var cursor = scanner.Read(stream, token).GetAsyncEnumerator(token);
        while (count != sampleSize && await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            var row = JsonRecord.ParseBounded(cursor.Current, settings.MaximumDepth);
            Observe(row, columns, settings.MapInferenceThreshold, settings.FieldAppearanceThreshold);
            count++;
        }

        return new([.. columns.Keys], Types(columns), AsyncEnumerable.Empty<object?[]>()) { JsonColumns = columns };
    }

    /// <summary>Streams all records of an input whose schema was discovered before.</summary>
    /// <param name="stream">Caller-owned readable input at its start.</param>
    /// <param name="columns">Frozen conversions in column order.</param>
    /// <param name="newlineDelimited">Whether each line must contain a single object.</param>
    /// <param name="settings">Bound reader settings.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Materialized rows.</returns>
    internal static IAsyncEnumerable<object?[]> Replay(Stream stream, Dictionary<string, JsonAutoColumn> columns, bool newlineDelimited, SqlFileOptions settings, CancellationToken token)
    {
        var scanner = new JsonObjectStream(settings.MaximumObjectSize, newlineDelimited, settings.MaximumDepth);
        var cursor = scanner.Read(stream, token).GetAsyncEnumerator(token);
        return Rows([], [.. columns.Values], columns, cursor, settings.MaximumDepth, token);
    }

    /// <summary>Reads array or successive object records without owning the input stream.</summary>
    /// <param name="stream">Caller-owned readable input.</param>
    /// <param name="token">Discovery and enumeration cancellation.</param>
    /// <param name="schemaOnly">Whether to close the discovery cursor without replaying records.</param>
    /// <param name="newlineDelimited">Whether each line must contain a single object.</param>
    /// <param name="settings">Optional JSON reader settings.</param>
    /// <returns>The frozen schema and a single-pass row stream.</returns>
    /// <exception cref="IOException">The replay sample exceeds the host limit.</exception>
    internal static async ValueTask<SqlFileData> ReadAsync(Stream stream, CancellationToken token, bool schemaOnly = false, bool newlineDelimited = false, SqlFileOptions? settings = null)
    {
        settings ??= Defaults;
        var scanner = new JsonObjectStream(settings.MaximumObjectSize, newlineDelimited, settings.MaximumDepth);
        var cursor = scanner.Read(stream, token).GetAsyncEnumerator(token);
        var transferred = false;
        try
        {
            var sample = new List<IReadOnlyDictionary<string, object?>>();
            var retainedCharacters = 0L;
            var columns = new Dictionary<string, JsonAutoColumn>(StringComparer.OrdinalIgnoreCase);
            while (sample.Count < SampleSize && await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                if (cursor.Current.Length > settings.MaxBufferedCharacters - retainedCharacters)
                {
                    throw new IOException("JSON schema replay character budget exceeded.");
                }

                retainedCharacters += cursor.Current.Length;
                var row = JsonRecord.ParseBounded(cursor.Current, settings.MaximumDepth);
                sample.Add(row);
                Observe(row, columns, settings.MapInferenceThreshold, settings.FieldAppearanceThreshold);
            }

            string[] names = [.. columns.Keys];
            var types = Types(columns);
            if (schemaOnly)
            {
                return new(names, types, AsyncEnumerable.Empty<object?[]>());
            }

            transferred = true;
            return new(names, types, Rows(sample, [.. columns.Values], columns, cursor, settings.MaximumDepth, token));
        }
        finally
        {
            if (!transferred)
            {
                await cursor.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Merges the fields of a sampled record into their columns.</summary>
    /// <param name="row">Sampled record.</param>
    /// <param name="columns">Columns in order of appearance.</param>
    /// <param name="mapThreshold">Nested map threshold.</param>
    /// <param name="appearanceThreshold">Average appearance threshold.</param>
    private static void Observe(IReadOnlyDictionary<string, object?> row, Dictionary<string, JsonAutoColumn> columns, int mapThreshold, double appearanceThreshold)
    {
        foreach (var pair in row)
        {
            ref var column = ref CollectionsMarshal.GetValueRefOrAddDefault(columns, pair.Key, out _);
            column ??= new(pair.Key, mapThreshold, appearanceThreshold);
            column.Observe(pair.Value);
        }
    }

    /// <summary>Formats the declarations of the sampled columns.</summary>
    /// <param name="columns">Columns in order of appearance.</param>
    /// <returns>SQL types in column order.</returns>
    private static string?[] Types(Dictionary<string, JsonAutoColumn> columns)
    {
        var result = new string?[columns.Count];
        var index = 0;
        foreach (var column in columns.Values)
        {
            result[index] = column.Declaration();
            index++;
        }

        return result;
    }

    /// <summary>Replays the prefix then streams the remaining records under the frozen schema.</summary>
    /// <param name="sample">Buffered prefix.</param>
    /// <param name="columns">Column conversions.</param>
    /// <param name="schema">Frozen column names.</param>
    /// <param name="cursor">Remaining JSON objects.</param>
    /// <param name="maximumDepth">Parser depth bound.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Materialized rows.</returns>
    /// <exception cref="JsonException">A row contains a field outside the sampled schema.</exception>
    private static async IAsyncEnumerable<object?[]> Rows(
        List<IReadOnlyDictionary<string, object?>> sample,
        JsonAutoColumn[] columns,
        Dictionary<string, JsonAutoColumn> schema,
        IAsyncEnumerator<string> cursor,
        int maximumDepth,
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
                var row = JsonRecord.ParseBounded(cursor.Current, maximumDepth);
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

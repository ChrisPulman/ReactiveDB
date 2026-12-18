// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Bounded schema discovery for caller-owned JSON streams.</summary>
public static class JsonAutoQueryExtensions
{
    /// <summary>SQL tokens and stream readers.</summary>
    private static readonly Regex Source = new(
        "'(?:(?:'')|[^'])*'|\"(?:(?:\"\")|[^\"])*\"|\\bread_(?:json_auto|json|ndjson_auto)\\s*\\(\\s*'input'\\s*\\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Caller-owned JSON stream operations.</summary>
    /// <param name="stream">Readable input.</param>
    extension(Stream stream)
    {
        /// <summary>Infers ordered columns from a bounded prefix and queries the replayed stream.</summary>
        /// <param name="sampleSize">Positive maximum sampled records.</param>
        /// <param name="maxObjectBytes">Positive maximum bytes per record.</param>
        /// <param name="sql">Query over a JSON reader of 'input'.</param>
        /// <param name="cancellationToken">Cancellation.</param>
        /// <returns>Projected rows.</returns>
        /// <exception cref="FormatException">No stream reader is present.</exception>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryJsonAutoAsync(
            int sampleSize,
            int maxObjectBytes,
            string sql,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(sql);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleSize);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxObjectBytes);
            var found = false;
            var newline = false;
            var bound = Source.Replace(sql, match =>
            {
                if (!match.Value.StartsWith("read_", StringComparison.OrdinalIgnoreCase))
                {
                    return match.Value;
                }

                found = true;
                newline = match.Value.StartsWith("read_ndjson", StringComparison.OrdinalIgnoreCase);
                return "input";
            });
            if (!found)
            {
                throw new FormatException("Expected a JSON reader over 'input'.");
            }

            return Execute(stream, sampleSize, maxObjectBytes, bound, newline, cancellationToken);
        }
    }

    /// <summary>Samples and binds without seeking or consuming records twice.</summary>
    /// <param name="stream">Input.</param>
    /// <param name="sampleSize">Sample bound.</param>
    /// <param name="limit">Record bound.</param>
    /// <param name="sql">Bound query.</param>
    /// <param name="newline">Line framing.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Projected rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Execute(
        Stream stream,
        int sampleSize,
        int limit,
        string sql,
        bool newline,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var cursor = new JsonObjectStream(limit, newline).Read(stream, cancellationToken).GetAsyncEnumerator(cancellationToken);
        var sample = new List<IReadOnlyDictionary<string, object?>>();
        var schema = new Dictionary<string, JsonAutoColumn>(StringComparer.OrdinalIgnoreCase);
        var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
        while (sample.Count < sampleSize && await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            var row = Parse(cursor.Current);
            sample.Add(row);
            foreach (var name in row.Keys)
            {
                if (!schema.TryGetValue(name, out var column))
                {
                    column = new(name);
                    schema.Add(name, column);
                    columns.Add(name, column.Read);
                }

                column.Observe(row[name]);
            }
        }

        await foreach (var row in Replay(sample, (cursor, cancellationToken)).QuerySql(sql, columns, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Replays the bounded prefix before reading the remaining records.</summary>
    /// <param name="sample">Buffered prefix.</param>
    /// <param name="input">Remaining input and cancellation.</param>
    /// <returns>All records once.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Replay(
        List<IReadOnlyDictionary<string, object?>> sample,
        (IAsyncEnumerator<string> Cursor, CancellationToken Cancellation) input)
    {
        foreach (var row in sample)
        {
            input.Cancellation.ThrowIfCancellationRequested();
            yield return row;
        }

        while (await input.Cursor.MoveNextAsync().ConfigureAwait(false))
        {
            input.Cancellation.ThrowIfCancellationRequested();
            yield return Parse(input.Cursor.Current);
        }
    }

    /// <summary>Projects object properties with last-key-wins semantics.</summary>
    /// <param name="text">JSON record.</param>
    /// <returns>Typed fields.</returns>
    /// <exception cref="JsonException">A record is not an object.</exception>
    private static Dictionary<string, object?> Parse(string text)
    {
        using var document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Expected object at input:$.");
        }

        var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            row[property.Name] = Convert(property.Value);
        }

        return row;
    }

    /// <summary>Preserves primitive types and represents nested values as independent JSON elements.</summary>
    /// <param name="value">JSON value.</param>
    /// <returns>Independent CLR value.</returns>
    private static object? Convert(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDecimal(out var number) && number.ToString(System.Globalization.CultureInfo.InvariantCulture) == value.GetRawText() => number,
        JsonValueKind.Number => value.Clone(),
        _ => value.Clone()
    };
}

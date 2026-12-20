// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Schema discovery for caller-owned JSON streams.</summary>
public static class JsonAutoQueryExtensions
{
    /// <summary>SQL tokens and stream readers.</summary>
    private static readonly Regex Source = new(
        "'(?:(?:'')|[^'])*'|\"(?:(?:\"\")|[^\"])*\"|\\bread_(?:json_auto|json|ndjson_auto)\\s*\\(\\s*'input'\\s*(?:,\\s*sample_size\\s*=\\s*(?<size>-1|[1-9][0-9]*)\\s*)?\\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Caller-owned JSON stream operations.</summary>
    /// <param name="stream">Readable input.</param>
    extension(Stream stream)
    {
        /// <summary>Infers ordered columns from a prefix or the full input and queries the replayed stream.</summary>
        /// <param name="sampleSize">Positive record count or -1 to inspect all records. SQL sample_size overrides this setting.</param>
        /// <param name="maxObjectBytes">Positive maximum bytes per record.</param>
        /// <param name="sql">Query over a JSON reader of 'input'.</param>
        /// <param name="cancellationToken">Cancellation.</param>
        /// <returns>Projected rows.</returns>
        /// <exception cref="FormatException">No stream reader is present.</exception>
        /// <remarks>Full sampling rewinds seekable streams and buffers all rows on forward-only streams.</remarks>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryJsonAutoAsync(
            int sampleSize,
            int maxObjectBytes,
            string sql,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(sql);
            if (sampleSize != -1)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleSize);
            }

            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxObjectBytes);
            var found = false;
            var newline = false;
            var bound = Source.Replace(sql, match =>
            {
                if (!match.Value.StartsWith("read_", StringComparison.OrdinalIgnoreCase))
                {
                    return match.Value;
                }

                if (match.Groups["size"] is { Success: true } size && !int.TryParse(size.ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out sampleSize))
                {
                    throw new FormatException("JSON sample_size exceeds the supported range.");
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

    /// <summary>Samples the input and replays either buffered records or a rewound stream.</summary>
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
        var origin = ReplayOrigin(stream, sampleSize);
        await using var cursor = new JsonObjectStream(limit, newline).Read(stream, cancellationToken).GetAsyncEnumerator(cancellationToken);
        var sample = new List<IReadOnlyDictionary<string, object?>>();
        var schema = new Dictionary<string, JsonAutoColumn>(StringComparer.OrdinalIgnoreCase);
        var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
        while ((sampleSize == -1 || sample.Count < sampleSize) && await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            var row = JsonRecord.Parse(cursor.Current);
            if (!origin.HasValue)
            {
                sample.Add(row);
            }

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

        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> records;
        if (origin.HasValue)
        {
            cancellationToken.ThrowIfCancellationRequested();
            stream.Position = origin.Value;
            records = new JsonObjectStream(limit, newline).Read(stream, cancellationToken).Select(JsonRecord.Parse);
        }
        else
        {
            records = Replay(sample, (cursor, cancellationToken));
        }

        await foreach (var row in records.QuerySql(sql, columns, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Records the starting offset only for a two-pass read.</summary>
    /// <param name="stream">Source to replay.</param>
    /// <param name="sampleSize">Sampling policy.</param>
    /// <returns>Starting position or null for a buffered prefix.</returns>
    private static long? ReplayOrigin(Stream stream, int sampleSize) => sampleSize == -1 && stream.CanSeek ? stream.Position : null;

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
            yield return JsonRecord.Parse(input.Cursor.Current);
        }
    }
}

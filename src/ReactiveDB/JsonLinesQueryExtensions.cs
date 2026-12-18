// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Queries newline-delimited JSON using explicit serialization and column metadata.</summary>
public static class JsonLinesQueryExtensions
{
    /// <summary>Recognizes object source calls and protects quoted tokens.</summary>
    private static readonly Regex ObjectSource = new(
        "'(?:(?:'')|[^'])*'|\"(?:(?:\"\")|[^\"])*\"|\\bread_(?:ndjson|json)_objects\\s*\\(\\s*'input'\\s*\\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Quoted SQL tokens and the supported stream source.</summary>
    private static readonly Regex Source = new(
        "'(?:(?:'')|[^'])*'|\"(?:(?:\"\")|[^\"])*\"|\\bread_ndjson\\s*\\(\\s*'input'\\s*\\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Caller-owned stream query members.</summary>
    /// <param name="stream">Readable stream.</param>
    extension(Stream stream)
    {
        /// <summary>Queries whole JSON values in a json column, leaving the input open.</summary>
        /// <param name="maxObjectBytes">Maximum UTF-8 bytes per value or NDJSON record.</param>
        /// <param name="sql">SQL using read_json_objects('input') or read_ndjson_objects('input').</param>
        /// <param name="cancellationToken">Cancellation.</param>
        /// <returns>Projected query rows.</returns>
        /// <exception cref="FormatException">Missing supported source.</exception>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryJsonObjectsAsync(int maxObjectBytes, string sql, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(sql);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxObjectBytes);
            var newline = false;
            var found = false;
            var bound = ObjectSource.Replace(sql, match =>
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
                throw new FormatException("Expected a JSON object reader over 'input'.");
            }

            IReadOnlyDictionary<string, Func<string, object?>> columns = new Dictionary<string, Func<string, object?>>(StringComparer.OrdinalIgnoreCase)
            { ["json"] = static value => value };
            return new JsonObjectStream(maxObjectBytes, newline).Read(stream, cancellationToken).QuerySql(bound, columns, cancellationToken);
        }

        /// <summary>Executes a SELECT over the caller-owned input stream, which remains open.</summary>
        /// <typeparam name="T">Record type.</typeparam>
        /// <param name="typeInfo">Generated serialization metadata.</param>
        /// <param name="columns">Explicit accessors, including handling JSON null records.</param>
        /// <param name="maxRecordBytes">Maximum byte length of a record.</param>
        /// <param name="sql">SQL selecting from read_ndjson('input').</param>
        /// <param name="cancellationToken">Query cancellation.</param>
        /// <returns>Projected query rows.</returns>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryJsonLinesAsync<T>(
            JsonTypeInfo<T> typeInfo,
            IReadOnlyDictionary<string, Func<T?, object?>> columns,
            int maxRecordBytes,
            string sql,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(columns);
            ArgumentNullException.ThrowIfNull(sql);
            var records = JsonLines.ReadAsync(stream, typeInfo, maxRecordBytes, cancellationToken);
            var bound = Source.Replace(sql, static match => match.Value.StartsWith("read_ndjson", StringComparison.OrdinalIgnoreCase) ? "input" : match.Value);
            return records.QuerySql(bound, columns, cancellationToken);
        }
    }
}

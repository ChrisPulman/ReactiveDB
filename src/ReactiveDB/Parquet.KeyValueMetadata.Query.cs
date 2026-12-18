// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Queries ordered file key/value metadata without decoding pages.</summary>
public static partial class Parquet
{
    /// <summary>File name column.</summary>
    private const string KeyValueFileNameColumn = "file_name";

    /// <summary>Value column.</summary>
    private const string KeyValueValueColumn = "value";

    /// <summary>Virtual footer position column.</summary>
    private const string KeyValueOrdinalColumn = "ordinal";

    /// <summary>Recognizes source references outside quoted tokens.</summary>
    private static readonly Regex KeyValueQuerySource = new(
        "'(''|[^'])*'|\"(\"\"|[^\"])*\"|\\bFROM\\s+parquet_kv_metadata\\s*\\(\\s*'input'\\s*\\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Queries parquet_kv_metadata('input') on a caller-owned stream.</summary>
    /// <param name="source">Readable seekable stream, which remains open.</param>
    /// <param name="sql">SELECT over file_name, key and value.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Selected rows with binary keys and nullable binary values.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The stream is unreadable or unseekable.</exception>
    /// <exception cref="FormatException">The source reference or footer is invalid.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryKeyValueMetadataAsync(Stream source, string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sql);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("A readable seekable stream is required.", nameof(source));
        }

        var bound = KeyValueQuerySource.Replace(sql, static match => match.Value[0] is '\'' or '"' ? match.Value : "FROM input");
        if (bound == sql)
        {
            throw new FormatException("Query requires FROM parquet_kv_metadata('input').");
        }

        var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase)
        {
            [KeyValueFileNameColumn] = static row => row[KeyValueFileNameColumn],
            ["key"] = static row => row["key"],
            [KeyValueValueColumn] = static row => row[KeyValueValueColumn],
            [KeyValueOrdinalColumn] = static row => row[KeyValueOrdinalColumn],
        };
        return SqlScope.Execute(bound, BindMetadata, cancellationToken).Rows;

        SqlResult BindMetadata(Match statement)
        {
            if (statement.Groups["right"].Success)
            {
                throw new FormatException("JOIN requires a database catalog.");
            }

            return SqlExtensions.Bind(KeyValueQueryRows(source, cancellationToken), statement, columns, cancellationToken, [KeyValueFileNameColumn, "key", KeyValueValueColumn]);
        }
    }

    /// <summary>Reads binary metadata entries in footer order.</summary>
    /// <param name="source">Caller-owned stream.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Metadata rows.</returns>
    /// <exception cref="FormatException">An entry has invalid binary fields.</exception>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> KeyValueQueryRows(Stream source, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var (metadata, _) = await ReadFooterAsync(source, cancellationToken).ConfigureAwait(false);
        if (metadata.ContainsKey(ReadValue5))
        {
            long ordinal = 0;
            foreach (var entry in ReadList(metadata, ReadValue5))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var fields = ReadStruct(entry);
                if (!fields.TryGetValue(1, out var key) || key is not byte[])
                {
                    throw new FormatException("Expected binary metadata key.");
                }

                _ = fields.TryGetValue(ReadValue2, out var value);
                if (value is not null and not byte[])
                {
                    throw new FormatException("Expected binary metadata value.");
                }

                yield return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    [KeyValueFileNameColumn] = "input",
                    ["key"] = key,
                    [KeyValueValueColumn] = value,
                    [KeyValueOrdinalColumn] = ordinal,
                };
                ordinal++;
            }
        }
    }
}

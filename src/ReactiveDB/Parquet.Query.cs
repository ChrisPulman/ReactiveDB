// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Queries caller-owned Parquet streams.</summary>
public static partial class Parquet
{
    /// <summary>Token offset of the input literal in a stream function call.</summary>
    private const int ParquetCallInput = 2;

    /// <summary>Token offset of the closing parenthesis in a stream function call.</summary>
    private const int ParquetCallClose = 3;

    /// <summary>Kelvin sign, which invariant regex ignore-case matching equates with k.</summary>
    private const char ParquetKelvinSign = '\u212A';

    /// <summary>Separates words from quoted values and punctuation for source validation.</summary>
    private static readonly Regex ParquetTokens = new(
        "'(?:''|[^'])*'|\"(?:\"\"|[^\"])*\"|\\w+|[^\\s]",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Queries data or footer metadata on a readable seekable input stream. The stream remains open.</summary>
    /// <param name="source">The readable seekable stream.</param>
    /// <param name="sql">The SELECT query.</param>
    /// <param name="cancellationToken">Cancels reading and querying.</param>
    /// <returns>The selected rows.</returns>
    /// <exception cref="ArgumentNullException">SQL is null.</exception>
    /// <exception cref="FormatException">The stream reference is missing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryParquetAsync(Stream source, string sql, CancellationToken cancellationToken) =>
        QueryParquetCore(source, sql, null, null, cancellationToken);

    /// <summary>Queries a Parquet stream with independent read limits for each enumeration.</summary>
    /// <param name="source">Readable seekable input that remains open.</param>
    /// <param name="sql">The SELECT query.</param>
    /// <param name="limits">File size limit and cumulative decode limits for the selected row groups.</param>
    /// <param name="cancellationToken">Cancels reading and querying.</param>
    /// <returns>The selected rows.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="FormatException">The stream reference is missing or invalid.</exception>
    /// <exception cref="InvalidDataException">Enumeration exceeds a configured limit.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryParquetAsync(
        Stream source,
        string sql,
        ParquetReadLimits limits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return QueryParquetCore(source, sql, limits, null, cancellationToken);
    }

    /// <summary>Queries a Parquet stream with optional read limits and scan controls.</summary>
    /// <param name="source">Readable seekable input that remains open.</param>
    /// <param name="sql">The SELECT query.</param>
    /// <param name="limits">Optional file size and cumulative decode limits.</param>
    /// <param name="options">Row group scan controls and observer.</param>
    /// <param name="cancellationToken">Cancels reading and querying.</param>
    /// <returns>The selected rows.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="FormatException">The stream reference is missing or invalid.</exception>
    /// <exception cref="InvalidDataException">Enumeration exceeds a configured limit.</exception>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryParquetAsync(
        Stream source,
        string sql,
        ParquetReadLimits? limits,
        ParquetScanOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return QueryParquetCore(source, sql, limits, options, cancellationToken);
    }

    /// <summary>Validates the input and binds a data or metadata query.</summary>
    /// <param name="source">Readable seekable stream.</param>
    /// <param name="sql">The SELECT query.</param>
    /// <param name="limits">Optional read limits.</param>
    /// <param name="options">Optional scan controls.</param>
    /// <param name="cancellationToken">Cancels reading and querying.</param>
    /// <returns>The selected rows.</returns>
    /// <exception cref="ArgumentNullException">SQL is null.</exception>
    /// <exception cref="FormatException">The stream reference is missing or invalid.</exception>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryParquetCore(
        Stream source,
        string sql,
        ParquetReadLimits? limits,
        ParquetScanOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ValidateReadSource(source);
        var (bound, function) = BindParquetSource(sql);
        return function?.ToUpperInvariant() switch
        {
            null => throw new FormatException("Expected a Parquet function over the input stream."),
            "PARQUET_FILE_METADATA" => QueryMetadataAsync(source, bound, true, limits, cancellationToken),
            "PARQUET_METADATA" => QueryMetadataAsync(source, bound, false, limits, cancellationToken),
            "PARQUET_SCHEMA" or "PARQUET_KV_METADATA" => throw new FormatException("Use the dedicated metadata query API."),
            _ => ExecuteParquetQueryAsync(source, bound, limits, options, cancellationToken),
        };
    }

    /// <summary>Binds scoped caller stream sources.</summary>
    /// <param name="sql">The SQL query.</param>
    /// <returns>The bound SQL and function.</returns>
    /// <exception cref="FormatException">A source is invalid or mixed.</exception>
    private static (string Bound, string? Function) BindParquetSource(string sql)
    {
        string? function = null;
        var normalized = SqlComments.Normalize(SqlSelectAliases.Normalize(sql, CancellationToken.None));
        var tokens = ParquetTokens.Matches(normalized);
        var sources = SqlStreamScope.Sources(normalized, tokens);
        var bound = new StringBuilder(normalized.Length);
        var copied = 0;
        for (var index = 0; index + ParquetCallClose < tokens.Count; index++)
        {
            if (!ParquetInputCall(tokens, index))
            {
                continue;
            }

            var start = tokens[index];
            if (!sources.Remove(start.Index))
            {
                throw new FormatException("Parquet functions are only permitted as query sources.");
            }

            var name = start.Value.Equals("parquet_scan", StringComparison.OrdinalIgnoreCase) ? "read_parquet" : start.Value;
            if (function is not null && !function.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException("A Parquet stream query cannot mix source functions.");
            }

            function = name;
            var close = tokens[index + ParquetCallClose];
            _ = bound.Append(normalized, copied, start.Index - copied).Append("input");
            copied = close.Index + close.Length;
            index += ParquetCallClose;
        }

        if (sources.Count != 0)
        {
            throw new FormatException("Expected a Parquet function over the input stream.");
        }

        return (bound.Append(normalized, copied, normalized.Length - copied).ToString(), function);
    }

    /// <summary>Recognizes an input stream function call spanning four tokens.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="index">Function name position.</param>
    /// <returns>Whether the tokens call a Parquet function over the input stream.</returns>
    private static bool ParquetInputCall(MatchCollection tokens, int index) =>
        ParquetFunctionName(tokens[index].Value)
        && tokens[index + 1].Value == "("
        && tokens[index + ParquetCallInput].Value.Equals("'input'", StringComparison.OrdinalIgnoreCase)
        && tokens[index + ParquetCallClose].Value == ")";

    /// <summary>Recognizes Parquet stream function names with invariant regex ignore-case equivalence.</summary>
    /// <param name="token">SQL token.</param>
    /// <returns>Whether the token names a Parquet stream function.</returns>
    /// <remarks>Invariant regex ignore-case matching also equates the Kelvin sign with k; ordinal ignore-case does not.</remarks>
    private static bool ParquetFunctionName(string token)
    {
        var folded = token.Replace(ParquetKelvinSign, 'k');
        return folded.Equals("read_parquet", StringComparison.OrdinalIgnoreCase)
            || folded.Equals("parquet_scan", StringComparison.OrdinalIgnoreCase)
            || folded.Equals("parquet_file_metadata", StringComparison.OrdinalIgnoreCase)
            || folded.Equals("parquet_metadata", StringComparison.OrdinalIgnoreCase)
            || folded.Equals("parquet_schema", StringComparison.OrdinalIgnoreCase)
            || folded.Equals("parquet_kv_metadata", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Builds column mappings from the footer, including empty tables.</summary>
    /// <param name="source">The input stream.</param>
    /// <param name="sql">The bound query.</param>
    /// <param name="limits">Optional read limits.</param>
    /// <param name="options">Optional scan controls.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ExecuteParquetQueryAsync(
        Stream source,
        string sql,
        ParquetReadLimits? limits,
        ParquetScanOptions? options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var context = await PrepareReadAsync(source, limits, cancellationToken, rawFutureLogical: options?.ReadUnknownLogicalTypesAsPhysical).ConfigureAwait(false);
        var (schema, schemaRows, plan) = context.Layout;
        var exclude = GroupFilter(source, context, sql, options, cancellationToken);
        var projection = plan is null ? null : PlanNestedProjection(schemaRows, plan, sql);
        var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase);
        for (var index = 1; index < schema.Count; index++)
        {
            if (plan is not null && schemaRows[index].Depth != 1)
            {
                continue;
            }

            var name = ReadText(ReadStruct(schema[index]), ReadValue4);
            Func<IReadOnlyDictionary<string, object?>, object?> read = row => row[name];
            columns.Add(name, plan is null ? read : BindNestedParquetField(schemaRows, index, read));
        }

        var fileRowNumber = options?.FileRowNumber;
        var flatColumns = plan is null ? PlanFlatProjection([.. columns.Keys], sql) : null;
        AddFileRowNumberSelector(columns, fileRowNumber);
        var rows = ReadRowsAsync(source, cancellationToken, (exclude, fileRowNumber, flatColumns), projection, context);
        await foreach (var row in rows.QuerySql(sql, columns, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Binds the optional virtual file row number alongside the physical scan columns.</summary>
    /// <param name="columns">SQL column selectors.</param>
    /// <param name="name">Requested virtual column name.</param>
    private static void AddFileRowNumberSelector(Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>> columns, string? name)
    {
        if (name is null)
        {
            return;
        }

        ValidateFileRowNumberName(name, columns.ContainsKey(name));
        columns.Add(name, row => row[name]);
    }
}

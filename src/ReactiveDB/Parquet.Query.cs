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
    /// <summary>Scope outside all parentheses.</summary>
    private const int ParquetRootScope = -1;

    /// <summary>Token offset of the input literal in a stream function call.</summary>
    private const int ParquetCallInput = 2;

    /// <summary>Token offset of the closing parenthesis in a stream function call.</summary>
    private const int ParquetCallClose = 3;

    /// <summary>Kelvin sign, which invariant regex ignore-case matching equates with k.</summary>
    private const char ParquetKelvinSign = '\u212A';

    /// <summary>Separates words from quoted values and punctuation for source validation.</summary>
    private static readonly Regex ParquetTokens = new(
        "'(?:''|[^'])*'|\"(?:\"\"|[^\"])*\"|\\w+|[^\\s]",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Queries data or footer metadata on a readable seekable input stream. The stream remains open.</summary>
    /// <param name="source">The readable seekable stream.</param>
    /// <param name="sql">The SELECT query.</param>
    /// <param name="cancellationToken">Cancels reading and querying.</param>
    /// <returns>The selected rows.</returns>
    /// <exception cref="ArgumentNullException">SQL is null.</exception>
    /// <exception cref="FormatException">The stream reference is missing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryParquetAsync(Stream source, string sql, CancellationToken cancellationToken) =>
        QueryParquetCore(source, sql, null, cancellationToken);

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
        return QueryParquetCore(source, sql, limits, cancellationToken);
    }

    /// <summary>Validates the input and binds a data or metadata query.</summary>
    /// <param name="source">Readable seekable stream.</param>
    /// <param name="sql">The SELECT query.</param>
    /// <param name="limits">Optional read limits.</param>
    /// <param name="cancellationToken">Cancels reading and querying.</param>
    /// <returns>The selected rows.</returns>
    /// <exception cref="ArgumentNullException">SQL is null.</exception>
    /// <exception cref="FormatException">The stream reference is missing or invalid.</exception>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryParquetCore(
        Stream source,
        string sql,
        ParquetReadLimits? limits,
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
            _ => ExecuteParquetQueryAsync(source, bound, limits, cancellationToken),
        };
    }

    /// <summary>Binds scoped caller stream sources.</summary>
    /// <param name="sql">The SQL query.</param>
    /// <returns>The bound SQL and function.</returns>
    /// <exception cref="FormatException">A source is invalid or mixed.</exception>
    private static (string Bound, string? Function) BindParquetSource(string sql)
    {
        string? function = null;
        var normalized = SqlComments.Normalize(sql);
        var tokens = ParquetTokens.Matches(normalized);
        var sources = ParquetSources(tokens, ParquetLocals(normalized, tokens));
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

    /// <summary>Finds scoped local relation visibility positions.</summary>
    /// <param name="normalized">Comment-free SQL.</param>
    /// <param name="tokens">SQL tokens.</param>
    /// <returns>Local relation visibility positions.</returns>
    private static Dictionary<(int Scope, string Name), int> ParquetLocals(string normalized, MatchCollection tokens)
    {
        var locals = new Dictionary<(int Scope, string Name), int>();
        var pendingLocals = new Dictionary<int, (int Scope, string Name)>();
        var recursiveScopes = new HashSet<int>();
        var scopes = new Stack<int>();
        scopes.Push(ParquetRootScope);
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index].Value;
            if (ParquetRecursive(tokens, index))
            {
                _ = recursiveScopes.Add(scopes.Peek());
            }

            if (token == "(")
            {
                scopes.Push(index);
            }
            else if (token == ")" && scopes.Count > 1)
            {
                if (pendingLocals.Remove(tokens[scopes.Pop()].Index, out var local))
                {
                    locals[local] = tokens[index].Index;
                }
            }
            else if (ParquetHeaderCandidate(tokens, index))
            {
                ParquetDeclare(normalized, tokens[index], scopes.Peek(), recursiveScopes, locals, pendingLocals);
            }
        }

        return locals;
    }

    /// <summary>Registers a local relation header in its declaring scope.</summary>
    /// <param name="normalized">Comment-free SQL.</param>
    /// <param name="token">Candidate name token.</param>
    /// <param name="scope">Declaring scope.</param>
    /// <param name="recursiveScopes">Scopes permitting recursive references.</param>
    /// <param name="locals">Registered visibility positions.</param>
    /// <param name="pendingLocals">Definitions waiting for their closing delimiter.</param>
    private static void ParquetDeclare(
        string normalized,
        Match token,
        int scope,
        HashSet<int> recursiveScopes,
        Dictionary<(int Scope, string Name), int> locals,
        Dictionary<int, (int Scope, string Name)> pendingLocals)
    {
        var header = SqlNesting.Header.Match(normalized[token.Index..]);
        if (!header.Success)
        {
            return;
        }

        var local = (scope, header.Groups["name"].Value.ToUpperInvariant());
        locals[local] = ParquetRootScope;
        if (recursiveScopes.Contains(scope))
        {
            return;
        }

        locals[local] = int.MaxValue;
        pendingLocals.Add(token.Index + header.Length - 1, local);
    }

    /// <summary>Finds physical source token positions.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="locals">Scoped local relation positions.</param>
    /// <returns>Unbound physical source positions.</returns>
    private static HashSet<int> ParquetSources(MatchCollection tokens, Dictionary<(int Scope, string Name), int> locals)
    {
        var sources = new HashSet<int>();
        var scopes = new Stack<int>();
        scopes.Push(ParquetRootScope);
        var contexts = new Stack<bool>();
        var queryContext = true;
        for (var index = 0; index + 1 < tokens.Count; index++)
        {
            var token = tokens[index].Value;
            if (token == "(")
            {
                contexts.Push(queryContext);
                scopes.Push(index);
                queryContext = tokens[index + 1].Value.Equals("FROM", StringComparison.OrdinalIgnoreCase);
            }
            else if (token == ")" && contexts.Count != 0)
            {
                queryContext = contexts.Pop();
                _ = scopes.Pop();
            }
            else if (token.Equals("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                queryContext = true;
            }

            if (!queryContext || !ParquetSourceKeyword(token))
            {
                continue;
            }

            var next = tokens[index + 1];
            if (next.Value != "(" && !ParquetLocalVisible(scopes, locals, next))
            {
                _ = sources.Add(next.Index);
            }
        }

        return sources;
    }

    /// <summary>Recognizes source clause keywords.</summary>
    /// <param name="token">SQL token.</param>
    /// <returns>Whether a source follows.</returns>
    private static bool ParquetSourceKeyword(string token) =>
        token.Equals("FROM", StringComparison.OrdinalIgnoreCase) || token.Equals("JOIN", StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognizes a recursive scope modifier.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="index">Current position.</param>
    /// <returns>Whether a recursive scope starts here.</returns>
    private static bool ParquetRecursive(MatchCollection tokens, int index) =>
        tokens[index].Value.Equals("RECURSIVE", StringComparison.OrdinalIgnoreCase)
        && index > 0 && tokens[index - 1].Value.Equals("WITH", StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognizes positions that can introduce local relation headers.</summary>
    /// <param name="tokens">SQL tokens.</param>
    /// <param name="index">Current position.</param>
    /// <returns>Whether to parse a header.</returns>
    private static bool ParquetHeaderCandidate(MatchCollection tokens, int index) =>
        index > 0 && (tokens[index - 1].Value.Equals("WITH", StringComparison.OrdinalIgnoreCase)
        || tokens[index - 1].Value.Equals("RECURSIVE", StringComparison.OrdinalIgnoreCase) || tokens[index - 1].Value == ",");

    /// <summary>Checks relation visibility in enclosing scopes.</summary>
    /// <param name="scopes">Enclosing scopes.</param>
    /// <param name="locals">Local relation visibility positions.</param>
    /// <param name="next">Source token.</param>
    /// <returns>Whether a local relation resolves this source.</returns>
    private static bool ParquetLocalVisible(Stack<int> scopes, Dictionary<(int Scope, string Name), int> locals, Match next)
    {
        foreach (var scope in scopes)
        {
            if (locals.TryGetValue((scope, next.Value.ToUpperInvariant()), out var visible) && next.Index > visible)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Builds column mappings from the footer, including empty tables.</summary>
    /// <param name="source">The input stream.</param>
    /// <param name="sql">The bound query.</param>
    /// <param name="limits">Optional read limits.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ExecuteParquetQueryAsync(
        Stream source,
        string sql,
        ParquetReadLimits? limits,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var context = await PrepareReadAsync(source, limits, cancellationToken).ConfigureAwait(false);
        var (schema, schemaRows, plan) = context.Layout;
        var exclude = plan is null ? PlanGroupExclusion(context.Footer.Metadata, schema, sql) : null;
        var projection = plan is null ? null : PlanNestedProjection(schemaRows, plan, sql);
        var rows = ReadRowsAsync(source, cancellationToken, exclude, projection, context);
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

        await foreach (var row in rows.QuerySql(sql, columns, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }
}

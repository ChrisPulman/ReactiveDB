// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Identifies file table calls and binds each to a private statement-local name.</summary>
internal static class SqlFileCalls
{
    /// <summary>Supported source names shared by the source recognizer and catalog audit.</summary>
    internal const string FunctionNames = "read_csv|read_csv_auto|read_json|read_json_auto|read_json_objects|read_ndjson|read_ndjson_auto|read_ndjson_objects|"
        + "read_parquet|parquet_scan|parquet_file_metadata|parquet_metadata|parquet_schema|parquet_kv_metadata|"
        + "read_text|read_blob|glob|read_xlsx|read_avro|read_orc|iceberg_scan|delta_scan";

    /// <summary>Finds supported source calls outside quoted tokens.</summary>
    private static readonly Regex Source = new(
        $$$"""'(?:[^']|'')*'|"(?:[^"]|"")*"|\x60(?:[^\x60]|\x60\x60)*\x60|\[(?:[^\]]|\]\])*\]|\b(?:FROM|JOIN)\s+(?<name>{{{FunctionNames}}})\s*\(""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        Regex.InfiniteMatchTimeout);

    /// <summary>Rewrites file calls and records their function names and parsed options.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <param name="reserved">Case-insensitive catalog relation names that cannot be used as private bindings.</param>
    /// <returns>Rewritten statement and private source bindings.</returns>
    /// <exception cref="FormatException">A call or its options are malformed.</exception>
    /// <exception cref="TimeoutException">File source recognition exceeded its time limit.</exception>
    internal static (string Sql, Dictionary<string, (string Function, SqlFileOptions Options)> Sources) Bind(string sql, IReadOnlySet<string>? reserved = null)
    {
        try
        {
            return BindCore(sql, reserved);
        }
        catch (RegexMatchTimeoutException)
        {
            // RegexMatchTimeoutException.Input can contain signed URLs.
            throw new TimeoutException("SQL file source recognition timed out.");
        }
    }

    /// <summary>Rewrites file calls before binding the remaining SQL.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <param name="reserved">Existing relation names.</param>
    /// <returns>Rewritten statement and private source bindings.</returns>
    private static (string Sql, Dictionary<string, (string Function, SqlFileOptions Options)> Sources) BindCore(string sql, IReadOnlySet<string>? reserved)
    {
        var sources = new Dictionary<string, (string Function, SqlFileOptions Options)>(StringComparer.OrdinalIgnoreCase);
        var input = SqlComments.Normalize(SqlSelectAliases.Normalize(SqlQuotedNames.Lower(sql), CancellationToken.None));
        StringBuilder? output = null;
        List<string>? aliases = null;
        var consumed = 0;
        var matches = Source.Matches(input);
        for (var index = 0; index < matches.Count; index++)
        {
            var match = matches[index];
            var name = match.Groups["name"];
            if (!name.Success || match.Index < consumed)
            {
                continue;
            }

            var open = match.Index + match.Length - 1;
            var close = SqlNesting.Close(input.AsSpan(), open + 1);
            var function = name.Value.ToLowerInvariant();
            var hasOptions = function is not ("read_text" or "read_blob") && !SqlFileParquetMetadata.Contains(function);
            var options = SqlFileOptions.Parse(input[(open + 1)..close], hasOptions);
            var key = NextKey(input, sources, reserved);
            sources.Add(key, (function, options));
            output ??= new(input.Length);
            _ = output.Append(input, consumed, name.Index - consumed).Append(key);
            consumed = close + 1;
            AppendAlias(output, input[(close + 1)..], name.Value, ref aliases);
        }

        if (output is null)
        {
            return (sql, sources);
        }

        _ = output.Append(input, consumed, input.Length - consumed);
        var statement = output.ToString();
        if (aliases is not null)
        {
            foreach (var alias in aliases)
            {
                statement = SqlNesting.NormalizeQualifier(statement, alias);
            }
        }

        return (statement, sources);
    }

    /// <summary>Names a source call without an alias after its function.</summary>
    /// <param name="output">Rewritten statement.</param>
    /// <param name="suffix">Text following the call.</param>
    /// <param name="functionName">Original function name.</param>
    /// <param name="aliases">Aliases requiring qualifier normalization.</param>
    private static void AppendAlias(StringBuilder output, string suffix, string functionName, ref List<string>? aliases)
    {
        _ = SqlNesting.SkipAlias(suffix, out _, out var existing);
        if (existing.Length != 0)
        {
            return;
        }

        _ = output.Append(" AS ").Append(functionName);
        aliases ??= [];
        aliases.Add(functionName);
    }

    /// <summary>Chooses a name absent from the original SQL and earlier calls.</summary>
    /// <param name="input">Normalized source statement.</param>
    /// <param name="sources">Names already bound.</param>
    /// <param name="reserved">Names already present in the catalog.</param>
    /// <returns>An unused private relation name.</returns>
    private static string NextKey(string input, Dictionary<string, (string Function, SqlFileOptions Options)> sources, IReadOnlySet<string>? reserved)
    {
        var candidate = sources.Count;
        var key = $"__file_source_{candidate}";
        while (input.Contains(key, StringComparison.OrdinalIgnoreCase) || sources.ContainsKey(key) || reserved?.Contains(key) == true)
        {
            candidate++;
            key = $"__file_source_{candidate}";
        }

        return key;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Resolves registered application table calls as statement-local sources.</summary>
internal static class SqlApplicationTables
{
    /// <summary>Finds source calls while skipping quoted SQL tokens.</summary>
    private static readonly Regex Source = new(
        "'(?:[^']|'')*'|\"(?:[^\"]|\"\")*\"|`(?:[^`]|``)*`|\\[(?:[^\\]]|\\]\\])*\\]|\\b(?:FROM|JOIN)\\s+(?<name>app_[A-Za-z0-9_]+)\\s*\\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Recognizes a quoted word alias after a source call.</summary>
    private static readonly Regex QuotedAlias = new(
        "\\A\\s+(?:AS\\s+)?\"(?<name>\\w+)\"",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Captures application sources and retains only services needed for scalar evaluation.</summary>
    /// <param name="sql">Normalized statement.</param>
    /// <param name="resolve">Catalog resolver.</param>
    /// <param name="bindings">Activated services.</param>
    /// <param name="token">Binding cancellation.</param>
    /// <returns>Bound statement, resolver and remaining scalar services.</returns>
    internal static (string Sql, Func<string, ISqlSource> Resolve, SqlStatementBindings? Bindings) Bind(
        string sql,
        Func<string, ISqlSource> resolve,
        SqlStatementBindings? bindings,
        CancellationToken token = default)
    {
        if (bindings is not { Tables.IsEmpty: false })
        {
            return (sql, resolve, bindings);
        }

        (sql, resolve) = Prepare(sql, resolve, bindings.Tables, token);
        return (sql, resolve, bindings.HasScalars || bindings.CallsTable(sql) ? bindings : null);
    }

    /// <summary>Rewrites registered calls and captures a distinct source for each occurrence.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="resolve">Captured source resolver.</param>
    /// <param name="functions">Registered application functions.</param>
    /// <param name="token">Binding cancellation.</param>
    /// <returns>Rewritten SQL and a resolver for its private bindings.</returns>
    private static (string Sql, Func<string, ISqlSource> Resolve) Prepare(
        string sql,
        Func<string, ISqlSource> resolve,
        ImmutableDictionary<string, ApplicationTableFunction> functions,
        CancellationToken token)
    {
        if (!sql.Contains("app_", StringComparison.OrdinalIgnoreCase))
        {
            return (sql, resolve);
        }

        Dictionary<string, ISqlSource>? sources = null;
        StringBuilder? output = null;
        List<string>? aliases = null;
        var consumed = 0;
        var matches = Source.Matches(sql);
        for (var index = 0; index < matches.Count; index++)
        {
            var match = matches[index];
            var name = match.Groups["name"];
            if (!name.Success || !functions.TryGetValue(name.Value, out var function))
            {
                continue;
            }

            var open = match.Index + match.Length - 1;
            var close = SqlNesting.Close(sql.AsSpan(), open + 1);
            object?[] arguments;
            try
            {
                arguments = SqlApplicationArguments.Parse(sql[(open + 1)..close], function.ArgumentTypes);
            }
            catch (FormatException) when (SqlSeries.UsesScalarArguments(sql[(open + 1)..close]))
            {
                continue;
            }

            sources ??= SqlSession.CreateRegistry<ISqlSource>();
            output ??= new();
            var key = NextKey(sql, sources);
            sources.Add(key, new SqlApplicationTableSource(function.Bind(arguments, token), arguments));
            _ = output.Append(sql, consumed, name.Index - consumed).Append(key);
            consumed = close + 1 + AppendAlias(output, sql[(close + 1)..], name.Value, ref aliases);
        }

        if (output is null)
        {
            return (sql, resolve);
        }

        _ = output.Append(sql, consumed, sql.Length - consumed);
        var statement = output.ToString();
        if (aliases is not null)
        {
            foreach (var alias in aliases)
            {
                statement = SqlNesting.NormalizeQualifier(statement, alias);
            }
        }

        return (statement, name => sources!.TryGetValue(name, out var source) ? source : resolve(name));
    }

    /// <summary>Preserves explicit aliases and normalizes quoted word aliases.</summary>
    /// <param name="output">Statement being rewritten.</param>
    /// <param name="suffix">Text following the source call.</param>
    /// <param name="functionName">Original function name.</param>
    /// <param name="aliases">Quoted aliases requiring qualifier normalization.</param>
    /// <returns>Number of suffix characters consumed.</returns>
    private static int AppendAlias(StringBuilder output, string suffix, string functionName, ref List<string>? aliases)
    {
        var quoted = QuotedAlias.Match(suffix);
        if (quoted.Success)
        {
            var alias = quoted.Groups["name"].Value;
            aliases ??= [];
            aliases.Add(alias);
            _ = output.Append(" AS ").Append(alias);
            return quoted.Length;
        }

        _ = SqlNesting.SkipAlias(suffix, out _, out var existing);
        if (existing.Length == 0)
        {
            _ = output.Append(" AS ").Append(functionName);
        }

        return 0;
    }

    /// <summary>Chooses a private name absent from the statement and earlier bindings.</summary>
    /// <param name="sql">Original statement.</param>
    /// <param name="sources">Already captured sources.</param>
    /// <returns>An unused source name.</returns>
    private static string NextKey(string sql, Dictionary<string, ISqlSource> sources)
    {
        var candidate = sources.Count;
        var key = $"__application_table_{candidate}";
        while (sql.Contains(key, StringComparison.OrdinalIgnoreCase) || sources.ContainsKey(key))
        {
            candidate++;
            key = $"__application_table_{candidate}";
        }

        return key;
    }
}

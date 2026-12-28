// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Immutable values shared by all consumers of one SQL clock.</summary>
/// <param name="context">Transaction or statement context.</param>
/// <param name="query">Original statement text.</param>
internal sealed class SqlClock(SqlTransactionContext context, string query)
{
    /// <summary>Hidden date binding.</summary>
    private const string DateKey = "\0date";

    /// <summary>Hidden time binding.</summary>
    private const string TimeKey = "\0time";

    /// <summary>Hidden timestamp binding.</summary>
    private const string StampKey = "\0timestamp";

    /// <summary>Hidden local timestamp binding.</summary>
    private const string LocalStampKey = "\0localtimestamp";

    /// <summary>Fast rejection for ordinary queries.</summary>
    private static readonly SearchValues<string> Candidates = SearchValues.Create(
        ["txid_current", "current_", "localtime", "today", "now", "transaction_timestamp", "age"],
        StringComparison.OrdinalIgnoreCase);

    /// <summary>Skips quoted literals and matches whole clock expressions.</summary>
    private static readonly Regex Expressions = new(
        @"'(?:[^']|'')*'|\b(?:current_date|current_time|current_timestamp|localtime|localtimestamp)\b|\b(?:txid_current|current_query_id|current_query|current_localtime|current_localtimestamp|age|today|now|transaction_timestamp|get_current_time|get_current_timestamp)\s*\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Box once for all rows.</summary>
    private readonly object _timestamp = context.Started;

    /// <summary>Session wall time without an offset or kind.</summary>
    private readonly object _localTimestamp = DateTime.SpecifyKind(Local(context.Started), DateTimeKind.Unspecified);

    /// <summary>Session calendar date.</summary>
    private readonly object _date = DateOnly.FromDateTime(Local(context.Started));

    /// <summary>Session time of day.</summary>
    private readonly object _time = TimeOnly.FromDateTime(Local(context.Started));

    /// <summary>Captures a clock only when the SQL contains an unquoted clock expression.</summary>
    /// <param name="sql">Source text.</param>
    /// <param name="started">Transaction start, if available.</param>
    /// <returns>Shared clock or null.</returns>
    internal static SqlClock? Bind(string sql, SqlTransactionContext? started)
    {
        if (sql.AsSpan().ContainsAny(Candidates))
        {
            foreach (var match in Expressions.EnumerateMatches(sql))
            {
                if (sql[match.Index] != '\'')
                {
                    return new(started ?? new SqlTransactionContext(), sql);
                }
            }
        }

        return null;
    }

    /// <summary>Resolves bare clock keywords after real columns.</summary>
    /// <param name="symbol">Input token.</param>
    /// <returns>Internal binding name.</returns>
    internal static string? Keyword(string symbol) => symbol.ToUpperInvariant() switch
    {
        "CURRENT_DATE" => DateKey,
        "CURRENT_TIME" or "LOCALTIME" => TimeKey,
        "CURRENT_TIMESTAMP" => StampKey,
        "LOCALTIMESTAMP" => LocalStampKey,
        _ => null,
    };

    /// <summary>Resolves zero-argument time functions.</summary>
    /// <param name="name">Uppercase function name.</param>
    /// <returns>Internal binding name.</returns>
    internal static string? Function(string name) => name switch
    {
        "TXID_CURRENT" => "\0txid",
        "CURRENT_QUERY_ID" => "\0queryid",
        "CURRENT_QUERY" => "\0query",
        "TODAY" => DateKey,
        "GET_CURRENT_TIME" or "CURRENT_LOCALTIME" => TimeKey,
        "NOW" or "TRANSACTION_TIMESTAMP" or "GET_CURRENT_TIMESTAMP" => StampKey,
        "CURRENT_LOCALTIMESTAMP" => LocalStampKey,
        _ => null,
    };

    /// <summary>Binds a mutation clock when needed.</summary>
    /// <typeparam name="T">Target row.</typeparam>
    /// <param name="sql">Command text.</param>
    /// <param name="started">Transaction start.</param>
    /// <param name="columns">Expression bindings.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void MapWrite<T>(string sql, SqlTransactionContext? started, Dictionary<string, Func<T, object?>> columns)
    {
        Bind(sql, started)?.Map(columns);
        if (started?.Connection is { } owner)
        {
            columns[SqlConnectionRandom.Key] = owner.Read;
        }
    }

    /// <summary>Exposes hidden readers after column expansion.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="columns">Expression bindings.</param>
    internal void Map<T>(Dictionary<string, Func<T, object?>> columns)
    {
        columns["\0txid"] = SqlProjectionReader<T>.Bind(_ => context.Identity, "UBIGINT");
        columns["\0query"] = SqlProjectionReader<T>.Bind(_ => context.Query ?? query, "VARCHAR");
        columns["\0queryid"] = SqlProjectionReader<T>.Bind(_ => context.QueryIdentity, "UBIGINT");
        columns[DateKey] = SqlProjectionReader<T>.Bind(_ => _date, "DATE");
        columns[TimeKey] = SqlProjectionReader<T>.Bind(_ => _time, "TIME");
        columns[StampKey] = SqlProjectionReader<T>.Bind(_ => _timestamp, "TIMESTAMP");
        columns[LocalStampKey] = SqlProjectionReader<T>.Bind(_ => _localTimestamp, "TIMESTAMP");
    }

    /// <summary>Projects the clock into the session time zone.</summary>
    /// <param name="started">UTC start.</param>
    /// <returns>Wall time.</returns>
    private static DateTime Local(DateTime started) => (DateTime)SqlSessionZone.Civil(started);
}

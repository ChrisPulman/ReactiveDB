// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Runs both sides of an optimizer comparison and describes a mismatch so that it can be reproduced.</summary>
internal static class OptimizerCorpus
{
    /// <summary>Compares typed results or error categories.</summary>
    /// <param name="database">Input database.</param>
    /// <param name="context">Seed and case description.</param>
    /// <param name="optimized">Optimized side.</param>
    /// <param name="reference">Reference side.</param>
    /// <param name="ordered">Whether the query fully orders its output.</param>
    /// <returns>Failure message or null, and both structured plans.</returns>
    internal static async Task<(string? Mismatch, string Plan, string ReferencePlan)> CompareAsync(
        Database database,
        string context,
        OptimizerCorpusQuery optimized,
        OptimizerCorpusQuery reference,
        bool ordered)
    {
        var (actual, plan) = await RunAsync(database, optimized, ordered);
        var (expected, referencePlan) = await RunAsync(database, reference, ordered);
        return (actual == expected ? null : Describe(context, (optimized.Sql, actual, plan), (reference.Sql, expected, referencePlan)), plan, referencePlan);
    }

    /// <summary>Applies the settings of one side, then reads its result and its measured plan.</summary>
    /// <param name="database">Input database.</param>
    /// <param name="query">Query and settings.</param>
    /// <param name="ordered">Whether to keep the row order.</param>
    /// <returns>Canonical result and structured plan.</returns>
    private static async Task<(string Result, string Plan)> RunAsync(Database database, OptimizerCorpusQuery query, bool ordered)
    {
        // These switches are local to the asynchronous flow of this method.
        SqlVectorization.Enabled = query.Vectorized;
        SqlVectorization.Mode = query.Mode;
        SqlIntegerJoin.WorkerLimit = query.JoinWorkers;
        foreach (var (name, value) in query.Settings)
        {
            _ = await database.ExecuteSqlAsync($"SET {name} = {value}", CancellationToken.None);
        }

        try
        {
            var result = await ReadAsync(database, query.Sql, ordered);
            var plan = await ReadAsync(database, $"EXPLAIN ({(query.Measured ? "ANALYZE, " : string.Empty)}FORMAT JSON) {query.Sql}", true);
            return (result, plan);
        }
        finally
        {
            foreach (var (name, _) in query.Settings)
            {
                _ = await database.ExecuteSqlAsync($"RESET {name}", CancellationToken.None);
            }
        }
    }

    /// <summary>Formats a typed multiset, an ordered sequence, one plan document or an exception category.</summary>
    /// <param name="database">Input database.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="ordered">Whether to keep the row order.</param>
    /// <returns>Canonical text.</returns>
    private static async Task<string> ReadAsync(Database database, string sql, bool ordered)
    {
        try
        {
            var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            if (rows is [var only] && only.TryGetValue(SqlExplainJsonFixture.Column, out var plan))
            {
                return (string)plan!;
            }

            var lines = Array.ConvertAll(rows, Format);
            if (!ordered)
            {
                Array.Sort(lines, StringComparer.Ordinal);
            }

            return string.Join(" | ", lines);
        }
        catch (Exception exception) when (exception is InvalidOperationException or OverflowException or FormatException or ArgumentException or InvalidCastException)
        {
            return $"!{exception.GetType().Name}";
        }
    }

    /// <summary>Describes both sides of a mismatch.</summary>
    /// <param name="context">Seed and case description.</param>
    /// <param name="optimized">SQL, result and structured plan of the optimized side.</param>
    /// <param name="reference">SQL, result and structured plan of the reference side.</param>
    /// <returns>Failure message.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Describe(string context, (string Sql, string Result, string Plan) optimized, (string Sql, string Result, string Plan) reference) =>
        string.Join(
            Environment.NewLine,
            context,
            $"optimized SQL: {optimized.Sql}",
            $"optimized result: {optimized.Result}",
            $"optimized plan: {optimized.Plan}",
            $"reference SQL: {reference.Sql}",
            $"reference result: {reference.Result}",
            $"reference plan: {reference.Plan}");

    /// <summary>Formats one row with value types.</summary>
    /// <param name="row">Result row.</param>
    /// <returns>Canonical row text.</returns>
    private static string Format(Row row)
    {
        var text = new StringBuilder();
        foreach (var (name, value) in row)
        {
            _ = text.Append(name).Append('=').Append(value is null ? "NULL" : $"{Convert.ToString(value, CultureInfo.InvariantCulture)}:{value.GetType().Name}").Append(';');
        }

        return text.ToString();
    }
}

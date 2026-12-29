// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Binds and runs the partitioned SQL join for supported integral inputs.</summary>
internal static class SqlIntegerJoin
{
    /// <summary>Maximum parallel partition workers per join.</summary>
    private const int MaximumWorkers = 4;

    /// <summary>Flow-local worker override for comparing physical plans.</summary>
    private static readonly AsyncLocal<int?> WorkerOverride = new();

    /// <summary>Gets or sets the worker override for this flow.</summary>
    internal static int? WorkerLimit
    {
        get => WorkerOverride.Value;
        set => WorkerOverride.Value = value;
    }

    /// <summary>Gets whether this statement opts into the bounded join operator.</summary>
    private static bool Enabled => SqlVectorization.Enabled
        && (WorkerLimit.HasValue || SqlStatementLimits.Active.QueryMemoryBytes < long.MaxValue);

    /// <summary>Lowers a join when its shape and resource policy permit bounded integer execution.</summary>
    /// <param name="left">Probe rows.</param>
    /// <param name="right">Build input.</param>
    /// <param name="probe">Probe labels, declarations and collations.</param>
    /// <param name="rightTypes">Build declarations.</param>
    /// <param name="keys">Resolved comparison columns.</param>
    /// <param name="join">SQL join kind and columns coalesced by NATURAL or USING.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Bound integer join, or null for the row path.</returns>
    internal static IAsyncEnumerable<SqlJoinPair>? TryBind(
        IAsyncEnumerable<object> left,
        SqlResult right,
        (string[] Names, string?[] Types, SqlCollation?[]? Policies) probe,
        string?[] rightTypes,
        (string Left, string Right, bool NullSafe)? keys,
        (string Kind, string[] Shared) join,
        CancellationToken token)
    {
        if (!Enabled
            || join.Kind is not ("" or "INNER" or "LEFT") || join.Shared.Length != 0
            || keys is not { NullSafe: false } names
            || !SupportedInputs(probe, names.Left, rightTypes, right))
        {
            return null;
        }

        var workers = Math.Clamp(WorkerLimit ?? Environment.ProcessorCount, 1, MaximumWorkers);
        SqlExplain.Field("join", workers == 1 ? "integer batch join" : "partitioned integer batch join");
        return Execute(left, right, (names.Left, names.Right), join.Kind == "LEFT", workers, token);
    }

    /// <summary>Detects the working set of a budgeted recursion, whose own storage needs the memory that a batch join would hold.</summary>
    /// <param name="right">Build input.</param>
    /// <returns>Whether the packed join serves the step instead.</returns>
    private static bool SharesBudget(SqlResult right) => right.Rows is SqlRecursiveRows;

    /// <summary>Checks the source declarations and comparison policies.</summary>
    /// <param name="probe">Probe labels, declarations and collations.</param>
    /// <param name="key">Probe key column.</param>
    /// <param name="rightTypes">Build declarations.</param>
    /// <param name="right">Build input.</param>
    /// <returns>Whether both inputs are eligible.</returns>
    private static bool SupportedInputs(
        (string[] Names, string?[] Types, SqlCollation?[]? Policies) probe,
        string key,
        string?[] rightTypes,
        SqlResult right)
    {
        if (probe.Types.Length == 0 || probe.Policies is not null || SharesBudget(right) || right.Origin is { Collations: not null } or { Hidden: not null })
        {
            return false;
        }

        var ordinal = Array.FindIndex(probe.Names, name => name.Equals(key, StringComparison.OrdinalIgnoreCase));
        return Supported(probe.Types[ordinal]) && Array.TrueForAll(rightTypes, Supported);
    }

    /// <summary>Builds bounded partitions and emits rows in original probe and duplicate order.</summary>
    /// <param name="left">Probe rows.</param>
    /// <param name="right">Build relation.</param>
    /// <param name="keys">Resolved key columns.</param>
    /// <param name="preserve">Whether to emit unmatched probe rows.</param>
    /// <param name="workers">Captured worker count.</param>
    /// <param name="token">Statement and consumer cancellation.</param>
    /// <returns>Joined pairs.</returns>
    private static async IAsyncEnumerable<SqlJoinPair> Execute(
        IAsyncEnumerable<object> left,
        SqlResult right,
        (string Left, string Right) keys,
        bool preserve,
        int workers,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var resources = SqlStatementLimits.Resources;
        var limits = SqlStatementLimits.Active;
        using var index = new SqlIntegerJoinIndex(resources, workers);
        using var rows = new SqlIntegerJoinRows(resources, right.Names);
        var ordinal = 0;
        await foreach (var row in right.Rows.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (row[keys.Right] is not { } value)
            {
                continue;
            }

            limits.CheckBuffer(ordinal + 1L);
            rows.Add(row, token);
            index.Add(Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture), ordinal, token);
            ordinal++;
        }

        rows.Complete(token);
        index.Complete(token);
        await foreach (var row in left.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var matched = false;
            if (SqlJoinLink.Read(row, keys.Left) is { } value)
            {
                var key = Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
                foreach (var position in index.Matches(key, token))
                {
                    matched = true;
                    yield return new(row, rows.Read(position, token));
                }
            }

            if (!matched && preserve)
            {
                yield return new(row, null);
            }
        }

        token.ThrowIfCancellationRequested();
    }

    /// <summary>Checks the supported declarations, whose CLR values can be restored losslessly.</summary>
    /// <param name="type">Bound declaration.</param>
    /// <returns>Whether the declaration uses a supported integer cell.</returns>
    private static bool Supported(string? type) => type is "INTEGER" or "BIGINT";
}

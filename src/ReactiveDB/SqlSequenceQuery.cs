// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds single-value sequence queries at a statement boundary.</summary>
internal static class SqlSequenceQuery
{
    /// <summary>One named sequence, with an optional output alias.</summary>
    private static readonly Regex Scalar = new(
        @"\A\s*SELECT\s+(?<function>NEXTVAL|CURRVAL)\s*\(\s*'(?<name>\w+)'\s*\)(?:\s+(?:AS\s+)?(?<alias>\w+))?\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Recognizes candidate query statements on the returning write path.</summary>
    /// <param name="sql">SQL statement.</param>
    /// <returns>Whether the statement begins a query.</returns>
    internal static bool IsSelection(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var text = sql.AsSpan().TrimStart();
        return text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("WITH", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("FROM", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Evaluates a scalar query against the supplied version.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="sequences">State before evaluation.</param>
    /// <param name="transaction">Writer when advancement is permitted.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>One scalar row or null for ordinary queries.</returns>
    /// <exception cref="InvalidOperationException">No writer or no prior value.</exception>
    internal static Dictionary<string, object?>? Evaluate(string sql, ImmutableDictionary<string, SqlSequence> sequences, DatabaseTransaction? transaction, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (!sql.Contains("val", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var match = Scalar.Match(sql.TrimEnd());
        if (!match.Success)
        {
            return null;
        }

        token.ThrowIfCancellationRequested();
        var name = match.Groups["name"].Value;
        var function = match.Groups["function"].Value;
        var alias = match.Groups["alias"];
        var value = function.Equals("NEXTVAL", StringComparison.OrdinalIgnoreCase)
            ? transaction?.NextValue(name) ?? throw new InvalidOperationException("NEXTVAL requires a write transaction.")
            : sequences[name].Current ?? throw new InvalidOperationException($"Sequence '{name}' has no current value.");
        return new(StringComparer.OrdinalIgnoreCase) { [alias.Success ? alias.Value : function] = value };
    }

    /// <summary>Builds the scalar result stream.</summary>
    /// <param name="row">Evaluated projection.</param>
    /// <returns>One-row result.</returns>
    internal static SqlResult Result(Dictionary<string, object?> row) => new([.. row.Keys], new[] { row }.ToAsyncEnumerable());
}

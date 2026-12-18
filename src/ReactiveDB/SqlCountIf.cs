// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes the conditional count aliases, which count accepted true predicates as BIGINT.</summary>
internal static class SqlCountIf
{
    /// <summary>Declared result type of both aliases.</summary>
    internal const string Declaration = "BIGINT";

    /// <summary>Checks whether a function name is a conditional count alias.</summary>
    /// <param name="function">Function name in any case.</param>
    /// <returns>Whether the name is <c>countif</c> or <c>count_if</c>.</returns>
    internal static bool Supports(string function) =>
        function.Equals("COUNTIF", StringComparison.OrdinalIgnoreCase) || function.Equals("COUNT_IF", StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks whether a complete reduction expression is a conditional count.</summary>
    /// <param name="expression">Reduction expression without a local filter.</param>
    /// <returns>Whether the expression is one conditional count call.</returns>
    internal static bool IsCall(string expression) =>
        SqlGrammar.AggregateCall.Match(expression) is { Success: true } call && Supports(call.Groups["function"].Value);
}

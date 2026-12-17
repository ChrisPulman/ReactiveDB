// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Matches regular expressions against complete SQL strings.</summary>
internal static class SqlSimilar
{
    /// <summary>Evaluates a bounded, culture-invariant full match with SQL null propagation.</summary>
    /// <param name="input">Input value.</param>
    /// <param name="pattern">Regular expression pattern.</param>
    /// <returns>Whether the entire input matches, or unknown for null operands.</returns>
    internal static bool? Match(object? input, object? pattern) =>
        input is null || pattern is null
            ? null
            : new SqlNamePattern(SqlMath.Text(pattern)!, true, false).Match(SqlMath.Text(input)!) is not null;
}

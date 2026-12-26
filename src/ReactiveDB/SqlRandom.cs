// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds random real generation.</summary>
internal static class SqlRandom
{
    /// <summary>Matches string literals before random calls.</summary>
    private static readonly Regex Calls = new(
        """'(?:[^']|'')*'|"(?:[^"]|"")*"|\bRANDOM\s*\(""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Identifies random calls outside quoted literals and identifiers.</summary>
    /// <param name="expression">Original select expression.</param>
    /// <returns>Whether the expression contains a random call.</returns>
    internal static bool ContainsCall(string expression)
    {
        if (!expression.Contains("random", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var match in Calls.EnumerateMatches(expression))
        {
            if (expression[match.Index] is not ('\'' or '"'))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Binds a zero-argument random generator.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="count">Argument count.</param>
    /// <returns>Generator, or null for an invalid arity.</returns>
    internal static Func<T, object?>? Bind<T>(int count) => count == 0 ? SqlProjectionReader<T>.Bind(static _ => new SqlSampleRandom(null).NextDouble(), "DOUBLE") : null;
}

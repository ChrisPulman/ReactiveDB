// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Identifies ordinary CTEs whose evaluations must not be duplicated.</summary>
internal static class SqlCteSafety
{
    /// <summary>Built-in calls that cannot be duplicated safely.</summary>
    private static readonly FrozenSet<string> VolatileCalls = new[]
    {
        "UUID", "UUIDV4", "UUIDV7", "GEN_RANDOM_UUID", "RANDOM", "SETSEED", "NEXTVAL", "CURRVAL", "SLEEP_MS",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Fast precheck before tokenizing definitions that might contain volatile operations.</summary>
    private static readonly Regex Candidates = new(
        @"\b(?:UUID|UUIDV4|UUIDV7|GEN_RANDOM_UUID|RANDOM|SETSEED|NEXTVAL|CURRVAL|SLEEP_MS)\s*\(|\b__APPLICATION_TABLE_",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Checks volatile functions and application-backed sources outside quoted text.</summary>
    /// <param name="text">Normalized definition body.</param>
    /// <param name="bindings">Captured application registrations.</param>
    /// <returns>Whether the definition needs shared evaluation.</returns>
    internal static bool RequiresMaterialization(string text, SqlStatementBindings? bindings)
    {
        if (bindings?.ContainsVolatileApplication(text) == true)
        {
            return true;
        }

        if (!Candidates.IsMatch(text))
        {
            return false;
        }

        var tokens = SqlTokens.Tokenize(text);
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            if (tokens[index].Kind != SqlTokenKind.Word)
            {
                continue;
            }

            var word = SqlTokens.Text(text, tokens[index]);
            if (tokens[index + 1].Kind == SqlTokenKind.Open && VolatileCalls.Contains(word))
            {
                return true;
            }

            if (word.StartsWith("__APPLICATION_TABLE_", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

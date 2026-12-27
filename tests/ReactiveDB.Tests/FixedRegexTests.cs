// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB.Tests;

/// <summary>Checks the match policy of the engine's fixed grammar patterns.</summary>
public sealed class FixedRegexTests
{
    /// <summary>Linear grammar matches must survive a paused or heavily loaded process.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LinearPatternsHaveNoDeadline()
    {
        var timed = new List<string>();
        var inspected = 0;
        foreach (var type in typeof(Database).Assembly.DefinedTypes)
        {
            if (type.ContainsGenericParameters)
            {
                continue;
            }

            foreach (var field in type.DeclaredFields)
            {
                if (!field.IsStatic || !field.IsInitOnly || field.FieldType != typeof(Regex)
                    || field.GetValue(null) is not Regex pattern || (pattern.Options & RegexOptions.NonBacktracking) == 0)
                {
                    continue;
                }

                inspected++;
                if (pattern.MatchTimeout != Regex.InfiniteMatchTimeout)
                {
                    timed.Add($"{type.Name}.{field.Name}");
                }
            }
        }

        await Assert.That(inspected).IsGreaterThan(0);
        await Assert.That(timed).IsEmpty();
    }
}

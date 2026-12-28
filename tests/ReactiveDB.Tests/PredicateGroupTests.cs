// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks null tests of expressions in parentheses.</summary>
public sealed class PredicateGroupTests
{
    /// <summary>A null test after a group applies to the value of the group.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Result cells.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("('a' || 'b') IS NULL AS a, ('a' || 'b') IS NOT NULL AS b, (NULL || 'b') IS NULL AS c", "False,True,True")]
    [Arguments("('a') IS NOT NULL AND (1 + 1) IS NOT NULL", "True")]
    [Arguments("(1 = 1) IS NULL AS a, (1 = NULL) IS NULL AS b, (1 = 1) IS TRUE AS c", "False,True,True")]
    public async Task GroupsAreNullTested(string expression, string expected) =>
        await Assert.That(await QueryAnswers.ReadAsync($"SELECT {expression}")).IsEqualTo(expected);

    /// <summary>A null test without its keyword is an error.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Part of the error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("('a' || 'b') IS", "")]
    public async Task IncompleteTestsFail(string expression, string expected)
    {
        var error = await Assert.That(async () => await QueryAnswers.ReadAsync($"SELECT {expression}")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains(expected);
    }
}

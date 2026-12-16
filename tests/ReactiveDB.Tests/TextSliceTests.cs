// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies clipping, suffix offsets and Unicode text units.</summary>
public sealed class TextSliceTests
{
    /// <summary>Applies text functions to constants and explicit nulls.</summary>
    /// <param name="expression">SQL scalar expression.</param>
    /// <param name="expected">Expected SQL result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("left('abcdef', 2)", "ab")]
    [Arguments("right('abcdef', -2)", "cdef")]
    [Arguments("left('abc', -9)", "")]
    [Arguments("right('abc', 99)", "abc")]
    [Arguments("left('😀cat', 1)", "😀")]
    [Arguments("right('a😀b', 2)", "😀b")]
    [Arguments("left_grapheme('éclair', 1)", "é")]
    [Arguments("right_grapheme('a👩‍💻', 1)", "👩‍💻")]
    [Arguments("substring_grapheme('aéb', 2, 1)", "é")]
    [Arguments("substr('a😀b', 2, 1)", "😀")]
    [Arguments("substring('abc', 0, 2)", "a")]
    [Arguments("substr('abcdef', -2)", "ef")]
    [Arguments("substring('abcdef', 4, -2)", "bc")]
    [Arguments("substr('abc', 9, 1)", "")]
    [Arguments("substr('abc', -8, 2)", "")]
    [Arguments("substr('😀', 2)", "")]
    [Arguments("reverse('a😀b')", "b😀a")]
    [Arguments("reverse('')", "")]
    [Arguments("reverse(NULL)", null)]
    [Arguments("left(NULL, 2)", null)]
    [Arguments("right('a', NULL)", null)]
    [Arguments("substr(NULL, 1)", null)]
    [Arguments("substr('a', NULL)", null)]
    [Arguments("substr('a', 1, NULL)", null)]
    public async Task Slice(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects missing or extra arguments at bind time.</summary>
    /// <param name="expression">Invalid function call.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("left('abc')")]
    [Arguments("reverse('a','b')")]
    [Arguments("substr('abc')")]
    [Arguments("substring('abc',1,2,3)")]
    public async Task Invalid(string expression) =>
        await Assert.That(() => new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None)).Throws<FormatException>();
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies extended grapheme boundaries and wide SQL slicing coordinates.</summary>
public sealed class GraphemeSliceTests
{
    /// <summary>Clips ranges without separating combining marks or joined emoji.</summary>
    /// <param name="expression">Scalar SQL expression.</param>
    /// <param name="expected">Expected result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("left_grapheme('é👩‍💻🇬🇧x', 2)", "é👩‍💻")]
    [Arguments("right_grapheme('é👩‍💻🇬🇧x', -2)", "🇬🇧x")]
    [Arguments("left_grapheme('é👩‍💻🇬🇧x', -1)", "é👩‍💻🇬🇧")]
    [Arguments("right_grapheme('é👩‍💻', 0)", "")]
    [Arguments("left_grapheme('', 1)", "")]
    [Arguments("substring_grapheme('é👩‍💻🇬🇧x', 2)", "👩‍💻🇬🇧x")]
    [Arguments("substr_grapheme('é👩‍💻🇬🇧x', -2, 1)", "🇬🇧")]
    [Arguments("substring_grapheme('é👩‍💻🇬🇧x', 4, -2)", "👩‍💻🇬🇧")]
    [Arguments("substring_grapheme('é👩‍💻', 0, 2)", "é")]
    [Arguments("substring_grapheme('é👩‍💻', 0, -1)", "")]
    [Arguments("substring_grapheme('é👩‍💻', 1, 0)", "")]
    [Arguments("substring_grapheme('é👩‍💻', 99, 2)", "")]
    [Arguments("substring_grapheme('é👩‍💻', -99, 2)", "")]
    [Arguments("left_grapheme('éx', 9223372036854775807)", "éx")]
    [Arguments("right_grapheme('éx', -9223372036854775807)", "")]
    [Arguments("substring_grapheme('éx', 9223372036854775807, 9223372036854775807)", "")]
    [Arguments("substring_grapheme('éx', 9223372036854775807, -9223372036854775807)", "éx")]
    [Arguments("left_grapheme(NULL, 1)", null)]
    [Arguments("right_grapheme('x', NULL)", null)]
    [Arguments("substring_grapheme(NULL, 1)", null)]
    [Arguments("substring_grapheme('x', NULL)", null)]
    [Arguments("substr_grapheme('x', 1, NULL)", null)]
    public async Task Slice(string expression, string? expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects unsupported arities.</summary>
    /// <param name="expression">Invalid function call.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("left_grapheme('x')")]
    [Arguments("right_grapheme('x', 1, 2)")]
    [Arguments("substr_grapheme('x')")]
    [Arguments("substring_grapheme('x', 1, 2, 3)")]
    public async Task Invalid(string expression) =>
        await Assert.That(() => new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None)).Throws<FormatException>();
}

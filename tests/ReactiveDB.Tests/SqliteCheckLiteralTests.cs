// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks which SQLite integer literals can be retained in CHECK declarations.</summary>
public sealed class SqliteCheckLiteralTests
{
    /// <summary>Signed 64-bit integer literals, including explicit signs and leading zeros, are retained.</summary>
    /// <param name="predicate">SQLite CHECK predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value >= -9223372036854775808")]
    [Arguments("value <= 9223372036854775807")]
    [Arguments("value = +42")]
    [Arguments("value = 00042")]
    [Arguments("value = -00042")]
    public async Task RetainsSupportedIntegerLiterals(string predicate)
    {
        var declaration = SqliteCheckPlan.Declare(predicate);
        await Assert.That(declaration.Contains("CHECK", StringComparison.OrdinalIgnoreCase)).IsTrue();
    }

    /// <summary>Unsupported or malformed literals do not produce a CHECK declaration.</summary>
    /// <param name="predicate">SQLite CHECK predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value = -9223372036854775809")]
    [Arguments("value = 9223372036854775808")]
    [Arguments("value = 1.5")]
    [Arguments("value = 1e2")]
    [Arguments("value = '42'")]
    [Arguments("value = X'2A'")]
    [Arguments("value = 0x2A")]
    [Arguments("value = +-42")]
    [Arguments("value = +")]
    [Arguments("value =")]
    public async Task OmitsUnsupportedLiterals(string predicate)
    {
        var declaration = SqliteCheckPlan.Declare(predicate);
        await Assert.That(declaration.Contains("CHECK", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }
}

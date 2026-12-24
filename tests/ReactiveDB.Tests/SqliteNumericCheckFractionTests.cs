// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Verifies portable SQLite real literal validation at precision boundaries.</summary>
public sealed class SqliteNumericCheckFractionTests
{
    /// <summary>Rejects malformed or inexact real literals and literals outside the supported precision.</summary>
    /// <param name="token">The literal magnitude to validate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0.000000000000000000000000000000")]
    [Arguments("1.2.3")]
    [Arguments("1__2.0")]
    [Arguments("9007199254740993.0")]
    public async Task Append_UnsupportedReal_ReturnsFalse(string token)
    {
        var sql = new StringBuilder();

        var accepted = SqliteCheckNumber.Append(sql, token, negative: false, real: true);

        await Assert.That(accepted).IsFalse();
    }

    /// <summary>Accepts exactly representable real literals, including zero and a high-word decimal significand.</summary>
    /// <param name="token">The literal magnitude to validate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("9007199254740992.0")]
    [Arguments("9007199254740994.0")]
    [Arguments("0.000000059604644775390625")]
    [Arguments("0.0")]
    public async Task Append_ExactlyRepresentableReal_ReturnsTrue(string token)
    {
        var sql = new StringBuilder();

        var accepted = SqliteCheckNumber.Append(sql, token, negative: false, real: true);

        await Assert.That(accepted).IsTrue();
    }
}

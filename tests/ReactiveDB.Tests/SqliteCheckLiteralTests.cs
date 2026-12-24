// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks which SQLite integer literals can be retained in CHECK declarations.</summary>
public sealed class SqliteCheckLiteralTests
{
    /// <summary>Declaration keyword for a retained constraint.</summary>
    private const string CheckKeyword = "CHECK";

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
        await Assert.That(declaration.Contains(CheckKeyword, StringComparison.OrdinalIgnoreCase)).IsTrue();
    }

    /// <summary>Preserves the signed value and regenerates the literal in destination syntax.</summary>
    /// <param name="predicate">SQLite constraint.</param>
    /// <param name="expected">Normalized destination constraint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value = 1e2", "CHECK (\"value\" = 100)")]
    [Arguments("value = -1.25e+2", "CHECK (\"value\" = -125)")]
    [Arguments("value >= 1_000E-0_2", "CHECK (\"value\" >= 10)")]
    [Arguments("value = 0x2A", "CHECK (\"value\" = 42)")]
    [Arguments("value >= 0xFFFF_FFFF_FFFF_FFFF", "CHECK (\"value\" >= -1)")]
    [Arguments("value >= 0x8000000000000000", "CHECK (\"value\" >= -9223372036854775808)")]
    [Arguments("-0xFF < value", "CHECK (-255 < \"value\")")]
    [Arguments("value <= -0Xffffffffffffffff", "CHECK (\"value\" <= 1)")]
    [Arguments("value < 1_000", "CHECK (\"value\" < 1000)")]
    public async Task RegeneratesIntegerConstants(string predicate, string expected) =>
        await Assert.That(SqliteCheckPlan.Declare(predicate).Contains(expected, StringComparison.Ordinal)).IsTrue();

    /// <summary>Rejects hexadecimal integers that would be rounded when converted to binary64.</summary>
    /// <param name="predicate">Source constraint.</param>
    /// <param name="retained">Whether the destination constraint is exact.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value <= 0x20_0000_0000_0000", true)]
    [Arguments("value <= 0x20_0000_0000_0001", false)]
    [Arguments("value >= 0xFFDF_FFFF_FFFF_FFFF", false)]
    [Arguments("value >= 1.2_5", true)]
    public async Task RealPrecision(string predicate, bool retained) =>
        await Assert.That(SqliteCheckPlan.Declare(predicate, "REAL").Contains(CheckKeyword, StringComparison.Ordinal)).IsEqualTo(retained);

    /// <summary>Unsupported or malformed literals do not produce a CHECK declaration.</summary>
    /// <param name="predicate">SQLite CHECK predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("value = -9223372036854775809")]
    [Arguments("value = 9223372036854775808")]
    [Arguments("value = 1.5")]
    [Arguments("value = 1e-2")]
    [Arguments("value = 125e-3")]
    [Arguments("value = 9007199254740993e0")]
    [Arguments("value = 1e19")]
    [Arguments("value = -1e19")]
    [Arguments("value = '42'")]
    [Arguments("value = X'2A'")]
    [Arguments("value = 0x")]
    [Arguments("value = 0x_2A")]
    [Arguments("value = 1__0")]
    [Arguments("value = 0x10000000000000000")]
    [Arguments("value = -0x8000000000000000")]
    [Arguments("value = +-42")]
    [Arguments("value = +")]
    [Arguments("value =")]
    public async Task OmitsUnsupportedLiterals(string predicate)
    {
        var declaration = SqliteCheckPlan.Declare(predicate);
        await Assert.That(declaration.Contains(CheckKeyword, StringComparison.OrdinalIgnoreCase)).IsFalse();
    }
}

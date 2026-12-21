// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks affinity applied after generated expressions are evaluated.</summary>
public sealed class SqliteGeneratedAffinityTests
{
    /// <summary>Converts eligible storage classes and retains other inputs.</summary>
    /// <param name="value">Expression result.</param>
    /// <param name="affinity">Column affinity.</param>
    /// <param name="expected">Converted value.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(12L, SqliteAffinity.Text, "12")]
    [Arguments(2D, SqliteAffinity.Text, "2.0")]
    [Arguments(1.5D, SqliteAffinity.Text, "1.5")]
    [Arguments("12", SqliteAffinity.Text, "12")]
    [Arguments(" 3.0e+5 ", SqliteAffinity.Numeric, 300_000L)]
    [Arguments("12", SqliteAffinity.Real, 12D)]
    [Arguments(12L, SqliteAffinity.Real, 12D)]
    [Arguments(2D, SqliteAffinity.Integer, 2L)]
    [Arguments(1.5D, SqliteAffinity.Numeric, 1.5D)]
    [Arguments("word", SqliteAffinity.Numeric, "word")]
    [Arguments("0x12", SqliteAffinity.Integer, "0x12")]
    [Arguments("1.2tail", SqliteAffinity.Real, "1.2tail")]
    [Arguments("9223372036854775808", SqliteAffinity.Integer, 9223372036854775808D)]
    [Arguments("12", SqliteAffinity.Any, "12")]
    [Arguments(2D, SqliteAffinity.Blob, 2D)]
    [Arguments("12", SqliteAffinity.Blob, "12")]
    public async Task ConvertsValues(object value, SqliteAffinity affinity, object expected) =>
        await Assert.That(SqliteGeneratedAffinity.Apply(value, affinity)).IsEqualTo(expected);

    /// <summary>Preserves blobs and null under every affinity.</summary>
    /// <param name="affinity">Column affinity.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(SqliteAffinity.Any)]
    [Arguments(SqliteAffinity.Blob)]
    [Arguments(SqliteAffinity.Text)]
    [Arguments(SqliteAffinity.Integer)]
    [Arguments(SqliteAffinity.Numeric)]
    [Arguments(SqliteAffinity.Real)]
    public async Task PreservesNullAndBlob(SqliteAffinity affinity)
    {
        byte[] bytes = [0, 255];
        await Assert.That(SqliteGeneratedAffinity.Apply(null, affinity)).IsNull();
        await Assert.That(ReferenceEquals(SqliteGeneratedAffinity.Apply(bytes, affinity), bytes)).IsTrue();
    }
}

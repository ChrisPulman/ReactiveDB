// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collation-aware join-key equality and hashing.</summary>
public sealed class SqlJoinKeyPolicyTests
{
    /// <summary>Checks that equivalent text has matching hashes under its policy.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TextPolicies()
    {
        const string original = "Alpha";
        const string upper = "ALPHA";
        const string supplementary = "\U0001F600";
        const string otherSupplementary = "\U0001F601";
        var noCase = SqlCollation.Parse("nocase");
        var noAccent = SqlCollation.Parse("noaccent");
        var combined = SqlCollation.Parse("nocase.noaccent");

        await Assert.That(SqlJoinKeys.Equal(original, upper, noCase)).IsTrue();
        await Assert.That(SqlJoinKeys.Hash(original, noCase)).IsEqualTo(SqlJoinKeys.Hash(upper, noCase));
        await Assert.That(SqlJoinKeys.Equal("café", "cafe", noAccent)).IsTrue();
        await Assert.That(SqlJoinKeys.Hash("café", noAccent)).IsEqualTo(SqlJoinKeys.Hash("cafe", noAccent));
        await Assert.That(SqlJoinKeys.Equal($"É{supplementary}", $"e{supplementary}", combined)).IsTrue();
        await Assert.That(SqlJoinKeys.Hash($"É{supplementary}", combined)).IsEqualTo(SqlJoinKeys.Hash($"e{supplementary}", combined));
        await Assert.That(SqlJoinKeys.Equal($"É{supplementary}", $"e{otherSupplementary}", combined)).IsFalse();
        await Assert.That(SqlJoinKeys.Equal(original, upper, noAccent)).IsFalse();
        await Assert.That(SqlJoinKeys.Equal("café", "cafe", noCase)).IsFalse();
    }

    /// <summary>Checks that absent policies preserve the ordinary key comparer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingPolicy()
    {
        const string value = "Text\U0001F600";
        await Assert.That(SqlJoinKeys.Equal(value, value, null)).IsTrue();
        await Assert.That(SqlJoinKeys.Equal("Text", "text", null)).IsEqualTo(SqlJoinKeys.Equal("Text", "text"));
        await Assert.That(SqlJoinKeys.Hash(value, null)).IsEqualTo(SqlJoinKeys.Hash(value));
    }

    /// <summary>Checks numeric, null, and mixed-type values retain ordinary join-key semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonTextValues()
    {
        const int number = 42;
        const long sameNumber = 42L;
        var policy = SqlCollation.Parse("nocase.noaccent");
        await Assert.That(SqlJoinKeys.Equal(number, sameNumber, policy)).IsTrue();
        await Assert.That(SqlJoinKeys.Hash(number, policy)).IsEqualTo(SqlJoinKeys.Hash(sameNumber, policy));
        await Assert.That(SqlJoinKeys.Hash(number, policy)).IsEqualTo(SqlJoinKeys.Hash(number));
        await Assert.That(SqlJoinKeys.Equal(null, null, policy)).IsEqualTo(SqlJoinKeys.Equal(null, null));
        await Assert.That(SqlJoinKeys.Equal(null, "text", policy)).IsEqualTo(SqlJoinKeys.Equal(null, "text"));
        await Assert.That(SqlJoinKeys.Equal("text", null, policy)).IsEqualTo(SqlJoinKeys.Equal("text", null));
        await Assert.That(SqlJoinKeys.Hash(null, policy)).IsEqualTo(SqlJoinKeys.Hash(null));
        await Assert.That(SqlJoinKeys.Equal("42", number, policy)).IsEqualTo(SqlJoinKeys.Equal("42", number));
        await Assert.That(SqlJoinKeys.Equal(number, "42", policy)).IsEqualTo(SqlJoinKeys.Equal(number, "42"));
    }
}

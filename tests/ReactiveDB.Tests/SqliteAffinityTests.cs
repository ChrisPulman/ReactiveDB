// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite declared type affinity resolution.</summary>
public sealed class SqliteAffinityTests
{
    /// <summary>Checks ordinary SQLite type names and rule precedence.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="expected">Expected affinity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INT", SqliteAffinity.Integer)]
    [Arguments("unsigned big int", SqliteAffinity.Integer)]
    [Arguments("FLOATING POINT", SqliteAffinity.Integer)]
    [Arguments("CHARINT", SqliteAffinity.Integer)]
    [Arguments("VARCHAR(255)", SqliteAffinity.Text)]
    [Arguments("CLOB", SqliteAffinity.Text)]
    [Arguments("text", SqliteAffinity.Text)]
    [Arguments("TEXTBLOB", SqliteAffinity.Text)]
    [Arguments("", SqliteAffinity.Blob)]
    [Arguments("blob", SqliteAffinity.Blob)]
    [Arguments("BLOBREAL", SqliteAffinity.Blob)]
    [Arguments("REAL", SqliteAffinity.Real)]
    [Arguments("FLOAT", SqliteAffinity.Real)]
    [Arguments("DOUBLE PRECISION", SqliteAffinity.Real)]
    [Arguments("STRING", SqliteAffinity.Numeric)]
    [Arguments("DECIMAL(10,5)", SqliteAffinity.Numeric)]
    [Arguments("ANY", SqliteAffinity.Numeric)]
    public async Task Resolve_OrdinaryTypes_UsesOrderedRules(string type, SqliteAffinity expected) =>
        await Assert.That(SqliteAffinityRules.Resolve(type, false)).IsEqualTo(expected);

    /// <summary>Checks each legal STRICT type, including case-insensitive names.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="expected">Expected affinity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("int", SqliteAffinity.Integer)]
    [Arguments("INTEGER", SqliteAffinity.Integer)]
    [Arguments("text", SqliteAffinity.Text)]
    [Arguments("blob", SqliteAffinity.Blob)]
    [Arguments("real", SqliteAffinity.Real)]
    [Arguments("any", SqliteAffinity.Any)]
    public async Task Resolve_StrictTypes_UsesDeclaredAffinity(string type, SqliteAffinity expected) =>
        await Assert.That(SqliteAffinityRules.Resolve(type, true)).IsEqualTo(expected);

    /// <summary>Rejects types that are invalid for STRICT tables.</summary>
    /// <param name="type">Invalid declared type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("VARCHAR(20)")]
    [Arguments("NUMERIC")]
    [Arguments("INT(4)")]
    [Arguments(" TEXT ")]
    public async Task Resolve_InvalidStrictType_Throws(string type) =>
        await Assert.That(() => SqliteAffinityRules.Resolve(type, true)).Throws<InvalidDataException>();

    /// <summary>Rejects null declared types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Resolve_NullType_Throws() =>
        await Assert.That(static () => SqliteAffinityRules.Resolve(null!, false)).Throws<ArgumentNullException>();
}

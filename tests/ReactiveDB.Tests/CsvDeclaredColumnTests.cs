// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared CSV map syntax and ordinary SQL conversions.</summary>
public sealed class CsvDeclaredColumnTests
{
    /// <summary>Resolves case-insensitive names and invariant scalar conversion.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ParsesTypedColumns()
    {
        const int expectedCount = 4;
        const int identifier = 42;
        const decimal amount = 12.34M;
        var columns = CsvDeclaredColumns.Parse(" {'name':'INTEGER','amount':'DECIMAL(18,2)','active':'BOOLEAN','owner''s label':'VARCHAR'} ");
        await Assert.That(columns.Count).IsEqualTo(expectedCount);
        await Assert.That(columns["NAME"]("42")).IsEqualTo(identifier);
        await Assert.That(columns["amount"]("12.34")).IsEqualTo(amount);
        await Assert.That((bool)columns["active"]("true")!).IsTrue();
        await Assert.That(columns["owner's label"]("日本語😀")).IsEqualTo("日本語😀");
        await Assert.That(string.Join(",", columns.Keys)).IsEqualTo("name,amount,active,owner's label");
    }

    /// <summary>Rejects malformed maps, duplicates, constraints and invalid type parameters.</summary>
    /// <param name="text">Invalid declaration text.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("")]
    [Arguments("{}")]
    [Arguments("{'':'INTEGER'}")]
    [Arguments("{' ':'INTEGER'}")]
    [Arguments("{'a':'INTEGER','A':'BIGINT'}")]
    [Arguments("{'a':'INTEGER',}")]
    [Arguments("{'a':'INTEGER'")]
    [Arguments("'a':'INTEGER'")]
    [Arguments("{a:'INTEGER'}")]
    [Arguments("{'a':INTEGER}")]
    [Arguments("{'a':'INTEGER' 'b':'INTEGER'}")]
    [Arguments("{'a':''}")]
    [Arguments("{'a':'unknown_type'}")]
    [Arguments("{'a':'DECIMAL(2,3)'}")]
    [Arguments("{'a':'DECIMAL(0,0)'}")]
    [Arguments("{'a':'INTEGER NOT NULL'}")]
    [Arguments("{'a':'INTEGER DEFAULT 1'}")]
    [Arguments("{'a':'INTEGER); SELECT 1'}")]
    public async Task RejectsMalformedDeclarations(string text) =>
        await Assert.That(() => CsvDeclaredColumns.Parse(text)).Throws<FormatException>();

    /// <summary>Rejects missing map text before parsing.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectsNullText() =>
        await Assert.That(static () => CsvDeclaredColumns.Parse(null!)).Throws<ArgumentNullException>();

    /// <summary>Rejects invalid cell text using the declared SQL column conversion rules.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RejectsInvalidValues()
    {
        var columns = CsvDeclaredColumns.Parse("{'a':'INTEGER'}");
        await Assert.That(() => columns["a"]("not an integer")).Throws<FormatException>();
    }
}

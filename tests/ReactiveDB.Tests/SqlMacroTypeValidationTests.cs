// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies validation of scalar macro parameter type declarations.</summary>
public sealed class SqlMacroTypeValidationTests
{
    /// <summary>Valid declarations are normalized without converting a value.</summary>
    /// <param name="declaration">The input type declaration.</param>
    /// <param name="expected">The normalized declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(" decimal ", "DECIMAL")]
    [Arguments("numeric", "NUMERIC")]
    [Arguments(" decimal ( 12 ) ", "DECIMAL(12,0)")]
    [Arguments(" numeric ( 12 , 3 ) ", "NUMERIC(12,3)")]
    [Arguments("DECIMAL(1,0)", "DECIMAL(1,0)")]
    [Arguments("DECIMAL(38,38)", "DECIMAL(38,38)")]
    [Arguments("  time   with time zone  ", "TIME WITH TIME ZONE")]
    [Arguments("integer", "INTEGER")]
    public async Task NormalizesValidDeclarations(string declaration, string expected) =>
        await Assert.That(SqlMacroType.Validate(declaration)).IsEqualTo(expected);

    /// <summary>Malformed or unsupported declarations fail validation.</summary>
    /// <param name="declaration">The invalid type declaration.</param>
    /// <param name="message">The expected diagnostic.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DECIMAL(12", "Invalid macro parameter type.")]
    [Arguments("DECIMAL()", "Invalid decimal parameter.")]
    [Arguments("DECIMAL(x)", "Invalid decimal parameter.")]
    [Arguments("DECIMAL(1,2,3)", "Invalid decimal parameters.")]
    [Arguments("DECIMAL(12,)", "Invalid decimal parameter.")]
    [Arguments("NUMERIC(12,-1)", "Invalid decimal parameter.")]
    [Arguments("DECIMAL(0)", "Decimal precision must be 1 through 38 and scale cannot exceed precision.")]
    [Arguments("DECIMAL(39)", "Decimal precision must be 1 through 38 and scale cannot exceed precision.")]
    [Arguments("NUMERIC(2,3)", "Decimal precision must be 1 through 38 and scale cannot exceed precision.")]
    [Arguments("unknown", "Unsupported cast target 'UNKNOWN'.")]
    public async Task RejectsInvalidDeclarations(string declaration, string message)
    {
        var exception = await Assert.That(() => SqlMacroType.Validate(declaration)).Throws<FormatException>();
        await Assert.That(exception?.Message).IsEqualTo(message);
    }
}

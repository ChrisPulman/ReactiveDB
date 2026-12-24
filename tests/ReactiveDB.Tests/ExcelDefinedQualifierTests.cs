// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks worksheet qualifiers in static defined-name ranges.</summary>
public sealed class ExcelDefinedQualifierTests
{
    /// <summary>Defined-name identifier used by the fixtures.</summary>
    private const string Name = "example";

    /// <summary>Invalid worksheet qualifiers leave both output values empty.</summary>
    /// <param name="expression">Unsupported or malformed sheet-qualified expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("!$A$1")]
    [Arguments("''!$A$1")]
    [Arguments("' '!$A$1")]
    [Arguments("   !$A$1")]
    [Arguments("12345678901234567890123456789012!$A$1")]
    [Arguments("'12345678901234567890123456789012'!$A$1")]
    [Arguments("Sheet Name!$A$1")]
    [Arguments("Sheet-Name!$A$1")]
    [Arguments("Sheet+Name!$A$1")]
    [Arguments("Sheet/Name!$A$1")]
    [Arguments("'A/B'!$A$1")]
    [Arguments("'A\\B'!$A$1")]
    [Arguments("'A:B'!$A$1")]
    [Arguments("'A?B'!$A$1")]
    [Arguments("'A*B'!$A$1")]
    [Arguments("'A[B'!$A$1")]
    [Arguments("'A]B'!$A$1")]
    [Arguments("'A\nB'!$A$1")]
    [Arguments("'A\tB'!$A$1")]
    [Arguments("Sheet'Name!$A$1")]
    [Arguments("'Open!$A$1")]
    [Arguments("'A'B'!$A$1")]
    [Arguments("'A''!$A$1")]
    [Arguments("'''A'!$A$1")]
    [Arguments("'A'''!$A$1")]
    [Arguments("Sheet1:Sheet2!$A$1")]
    [Arguments("'Sheet1:Sheet2'!$A$1")]
    [Arguments("[Book.xlsx]Data!$A$1")]
    [Arguments("'[Book.xlsx]Data'!$A$1")]
    [Arguments("'Data'!Other!$A$1")]
    public async Task RejectsInvalidQualifier(string expression)
    {
        var defined = new ExcelDefinedName(Name, expression, null, false);
        var matched = defined.TryGetRange(out var sheetName, out var range);
        await Assert.That(matched).IsFalse();
        await Assert.That(sheetName).IsEqualTo(string.Empty);
        await Assert.That(range).IsEqualTo(string.Empty);
    }

    /// <summary>Valid quoted and unquoted names preserve the absolute range and unescape apostrophes.</summary>
    /// <param name="expression">Supported sheet-qualified expression.</param>
    /// <param name="sheet">Expected unescaped worksheet name.</param>
    /// <param name="address">Expected unchanged range.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Data_1.a!$A$1", "Data_1.a", "$A$1")]
    [Arguments("'O''Brien 2'!$A$1:$B$2", "O'Brien 2", "$A$1:$B$2")]
    [Arguments("'Sheet-Name'!$C$3", "Sheet-Name", "$C$3")]
    [Arguments("1234567890123456789012345678901!$A$1", "1234567890123456789012345678901", "$A$1")]
    public async Task AcceptsValidQualifier(string expression, string sheet, string address)
    {
        var defined = new ExcelDefinedName(Name, expression, null, false);
        var matched = defined.TryGetRange(out var sheetName, out var range);
        await Assert.That(matched).IsTrue();
        await Assert.That(sheetName).IsEqualTo(sheet);
        await Assert.That(range).IsEqualTo(address);
    }
}

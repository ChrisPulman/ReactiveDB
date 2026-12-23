// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks strict static absolute coordinate recognition for defined names.</summary>
public sealed class ExcelDefinedSyntaxTests
{
    /// <summary>Rejects nonstatic, relative and malformed expressions and clears both outputs.</summary>
    /// <param name="expression">Unsupported defined-name expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("Data!A1")]
    [Arguments("Data!$A1")]
    [Arguments("Data!A$1")]
    [Arguments("$A$1")]
    [Arguments("Data!$A$1:B2")]
    [Arguments("Data!$A$0")]
    [Arguments("Data!$A$01")]
    [Arguments("Data!$A$-1")]
    [Arguments("Data!$A$1048577")]
    [Arguments("Data!$XFE$1")]
    [Arguments("Data!$XFD$1048577")]
    [Arguments("Data!$B$2:$A$1")]
    [Arguments("Data!$B$1:$A$2")]
    [Arguments("Data!$A$2:$B$1")]
    [Arguments("Data!$A$1:$B$2:$C$3")]
    [Arguments("Data!$A$1,Data!$B$2")]
    [Arguments("Data!$A$1;$B$2")]
    [Arguments("=Data!$A$1")]
    [Arguments("SUM(Data!$A$1:$B$2)")]
    [Arguments("OFFSET(Data!$A$1,0,0)")]
    [Arguments("[other.xlsx]Data!$A$1")]
    [Arguments("'[other.xlsx]Data'!$A$1")]
    [Arguments("Data:Other!$A$1")]
    [Arguments("'Data:Other'!$A$1")]
    [Arguments("'O'Brien 2'!$A$1")]
    [Arguments("'Data!$A$1")]
    [Arguments("!$A$1")]
    [Arguments("Data!$A$1 ")]
    [Arguments("Data! $A$1")]
    [Arguments("Data!$A$1+1")]
    [Arguments("Data!#REF!")]
    public async Task UnsupportedExpressionsReturnFalse(string? expression)
    {
        var name = new ExcelDefinedName("candidate", expression!, null, false);
        var recognized = name.TryGetRange(out var sheet, out var range);
        await Assert.That(recognized).IsFalse();
        await Assert.That(sheet).IsEqualTo(string.Empty);
        await Assert.That(range).IsEqualTo(string.Empty);
    }

    /// <summary>Accepts absolute boundary cells and preserves their original coordinate spelling.</summary>
    /// <param name="expression">Valid static expression.</param>
    /// <param name="expectedSheet">Unescaped worksheet name.</param>
    /// <param name="expectedRange">Original absolute coordinate text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Data!$A$1", "Data", "$A$1")]
    [Arguments("Data!$XFD$1048576", "Data", "$XFD$1048576")]
    [Arguments("Data!$A$1:$XFD$1048576", "Data", "$A$1:$XFD$1048576")]
    [Arguments("'O''Brien 2'!$a$1:$b$2", "O'Brien 2", "$a$1:$b$2")]
    public async Task AbsoluteBoundariesRemainSupported(string expression, string expectedSheet, string expectedRange)
    {
        var name = new ExcelDefinedName("boundary", expression, null, false);
        await Assert.That(name.TryGetRange(out var sheet, out var range)).IsTrue();
        await Assert.That(sheet).IsEqualTo(expectedSheet);
        await Assert.That(range).IsEqualTo(expectedRange);
    }
}

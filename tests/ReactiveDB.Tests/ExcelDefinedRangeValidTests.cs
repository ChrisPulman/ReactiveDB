// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks supported static defined-name ranges and sheet names.</summary>
public sealed class ExcelDefinedRangeValidTests
{
    /// <summary>Extracts the exact sheet name and original absolute range from supported expressions.</summary>
    /// <param name="expression">Stored defined-name expression.</param>
    /// <param name="expectedSheet">Unquoted and unescaped sheet name.</param>
    /// <param name="expectedRange">Original absolute cell or rectangle.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Data!$A$1", "Data", "$A$1")]
    [Arguments("Data!$A$1:$C$2", "Data", "$A$1:$C$2")]
    [Arguments("Data_23.V1!$AA$99:$AZ$100", "Data_23.V1", "$AA$99:$AZ$100")]
    [Arguments("DATA!$XFD$1048576:$XFD$1048576", "DATA", "$XFD$1048576:$XFD$1048576")]
    [Arguments("data!$xFd$1:$xFd$1048576", "data", "$xFd$1:$xFd$1048576")]
    [Arguments("'O''Brien 2'!$A$1", "O'Brien 2", "$A$1")]
    [Arguments("'A''B''C'!$AA$99:$XFD$1048576", "A'B'C", "$AA$99:$XFD$1048576")]
    [Arguments("'Q!R & Data'!$B$2", "Q!R & Data", "$B$2")]
    [Arguments("日本語!$A$1", "日本語", "$A$1")]
    [Arguments("Ångström.1!$A$1:$B$2", "Ångström.1", "$A$1:$B$2")]
    [Arguments("'𝄞 café'!$A$1", "𝄞 café", "$A$1")]
    public async Task TryGetRange_ExtractsAbsoluteReferences(string expression, string expectedSheet, string expectedRange)
    {
        var defined = new ExcelDefinedName("chosen", expression, null, false);
        var success = defined.TryGetRange(out var sheet, out var range);
        await Assert.That(success).IsTrue();
        await Assert.That(sheet).IsEqualTo(expectedSheet);
        await Assert.That(range).IsEqualTo(expectedRange);
    }
}

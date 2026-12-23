// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordered discovery of workbook and worksheet scoped defined names.</summary>
public sealed class ExcelDefinedDiscoveryTests
{
    /// <summary>Discovers visibility flags, scopes and expressions without rewriting them.</summary>
    /// <param name="withToken">Whether to use the cancellation overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PreservesOrderScopesVisibilityAndExpressions(bool withToken)
    {
        const string xml = """
            <definedName name="Report">Data!$A$1:$B$2</definedName>
            <definedName name="report" localSheetId="0" hidden="false">  SUM(1,2)  </definedName>
            <definedName name="REPORT" localSheetId="1" hidden="0">'O''Brien 2'!$A$1</definedName>
            <definedName name="HiddenText" hidden="true">"A"&amp;"B"</definedName>
            <definedName name="HiddenNumber" hidden="1">=1+2</definedName>
            <definedName name="_xlnm.Print_Area" localSheetId="0">Data!$A$1</definedName>
            """;
        ExcelDefinedName[] expected =
        [
            new("Report", "Data!$A$1:$B$2", null, false),
            new("report", "  SUM(1,2)  ", "Data", false),
            new("REPORT", "'O''Brien 2'!$A$1", "O'Brien 2", false),
            new("HiddenText", "\"A\"&\"B\"", null, true),
            new("HiddenNumber", "=1+2", null, true),
            new("_xlnm.Print_Area", "Data!$A$1", "Data", false),
        ];
        await using var stream = ExcelDefinedFixture.Create(xml);
        var names = withToken
            ? await ExcelWorkbook.ReadDefinedNamesAsync(stream, CancellationToken.None)
            : await ExcelWorkbook.ReadDefinedNamesAsync(stream);

        await Assert.That(names.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(names[index]).IsEqualTo(expected[index]);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }
}

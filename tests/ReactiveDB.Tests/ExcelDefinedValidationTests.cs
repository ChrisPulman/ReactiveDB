// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks required defined-name metadata and scope uniqueness.</summary>
public sealed class ExcelDefinedValidationTests
{
    /// <summary>Rejects a different document type in the workbook part.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectUnexpectedWorkbookRoot()
    {
        await using var stream = ExcelDefinedFixture.Create(string.Empty, "worksheet");
        await Assert.That(async () => await ExcelWorkbook.ReadDefinedNamesAsync(stream)).Throws<InvalidDataException>();
    }

    /// <summary>Missing or blank fields and case-insensitive duplicates in one scope are invalid.</summary>
    /// <param name="names">Defined-name XML elements.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("<definedName name='Nested'>Data!<part>$A$1</part></definedName>")]
    [Arguments("<definedName>Data!$A$1</definedName>")]
    [Arguments("<definedName name=''>Data!$A$1</definedName>")]
    [Arguments("<definedName name='   '>Data!$A$1</definedName>")]
    [Arguments("<definedName name='Valid'/>")]
    [Arguments("<definedName name='Valid'></definedName>")]
    [Arguments("<definedName name='Valid'>   </definedName>")]
    [Arguments("<definedName name='Total'>Data!$A$1</definedName><definedName name='tOtAl'>Data!$B$1</definedName>")]
    [Arguments("<definedName name='Total' localSheetId='0'>Data!$A$1</definedName><definedName name='total' localSheetId='0'>Data!$B$1</definedName>")]
    [Arguments("<definedName name='Total' localSheetId='1'>Data!$A$1</definedName><definedName name='TOTAL' localSheetId='1'>Data!$B$1</definedName>")]
    public async Task RejectsInvalidMetadata(string names)
    {
        await using var source = ExcelDefinedFixture.Create(names);
        await Assert.That(async () => await ExcelWorkbook.ReadDefinedNamesAsync(source, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>The same name may coexist globally and separately in two local sheet scopes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task AllowsSameNameInDifferentScopes()
    {
        const string names = "<definedName name='Total'>Data!$A$1</definedName>"
            + "<definedName name='total' localSheetId='0'>Data!$B$1</definedName>"
            + "<definedName name='TOTAL' localSheetId='1'>Data!$A$2</definedName>";
        await using var source = ExcelDefinedFixture.Create(names);
        var result = await ExcelWorkbook.ReadDefinedNamesAsync(source, CancellationToken.None);
        const int count = 3;
        const int secondLocal = 2;
        await Assert.That(result.Count).IsEqualTo(count);
        await Assert.That(result[0].Scope).IsNull();
        await Assert.That(result[1].Scope).IsEqualTo("Data");
        await Assert.That(result[secondLocal].Scope).IsEqualTo("O'Brien 2");
        await Assert.That(result[0].Name).IsEqualTo("Total");
        await Assert.That(result[1].Name).IsEqualTo("total");
        await Assert.That(result[secondLocal].Name).IsEqualTo("TOTAL");
    }
}

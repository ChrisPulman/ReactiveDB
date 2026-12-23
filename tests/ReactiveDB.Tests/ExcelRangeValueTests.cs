// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks selected worksheet cell payloads without formula evaluation.</summary>
public sealed class ExcelRangeValueTests
{
    /// <summary>Returns cached formula results, escaped rich text and typed stored values.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SelectedCellsUseStoredValues()
    {
        const string data = """
            <row r="1">
              <c r="A1"><f>1/0</f><v>42</v></c>
              <c r="B1" t="inlineStr"><is><r><t>A &amp; </t></r><r><t>&lt;B&gt; 😀</t></r></is></c>
              <c r="C1" t="b"><v>1</v></c>
              <c r="D1" t="b"><v>0</v></c>
              <c r="E1" t="e"><v>#DIV/0!</v></c>
              <c r="F1" t="d"><v>2024-01-02T03:04:05Z</v></c>
              <c r="G1" t="str"><f>UNKNOWN()</f><v>cached &amp; text</v></c>
              <c r="H1"><f>1+1</f></c>
            </row>
            """;
        await using var stream = ExcelRangeFixture.Create(data);
        var row = await ExcelWorkbook.ReadRangeAsync(stream, "A1:H1", null, CancellationToken.None).SingleAsync();
        const int width = 8;
        const decimal cached = 42;
        const int trueIndex = 2;
        const int falseIndex = 3;
        const int errorIndex = 4;
        const int dateIndex = 5;
        const int textIndex = 6;
        const int uncachedIndex = 7;
        await Assert.That(row.Length).IsEqualTo(width);
        await Assert.That(row[0]).IsEqualTo(cached);
        await Assert.That(row[1]).IsEqualTo("A & <B> 😀");
        await Assert.That((bool)row[trueIndex]!).IsTrue();
        await Assert.That((bool)row[falseIndex]!).IsFalse();
        await Assert.That(row[errorIndex]).IsEqualTo("#DIV/0!");
        await Assert.That(row[dateIndex]).IsEqualTo("2024-01-02T03:04:05Z");
        await Assert.That(row[textIndex]).IsEqualTo("cached & text");
        await Assert.That(row[uncachedIndex]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects malformed selected Boolean payloads.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InvalidSelectedBooleanIsRejected()
    {
        await using var stream = ExcelRangeFixture.Create("""<row r="1"><c r="A1" t="b"><v>true</v></c></row>""");
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, "A1", null, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
    }
}

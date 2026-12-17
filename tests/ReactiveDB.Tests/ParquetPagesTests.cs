// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical page wire fixtures.</summary>
public sealed class ParquetPagesTests
{
    /// <summary>Fixture integer.</summary>
    private const int ExpectedValue = 42;

    /// <summary>Physical type.</summary>
    private const string IntegerType = "INT32";

    /// <summary>A compact header followed by one little endian integer.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsWirePage()
    {
        byte[] data = [0x15, 0, 0x15, 8, 0x15, 8, 0x2c, 0x15, 2, 0x15, 0, 0x15, 6, 0x15, 6, 0, 0, 42, 0, 0, 0];
        var values = ParquetPages.Decode(data, IntegerType, 0, false, 0, 1, default);
        await Assert.That(values[0]).IsEqualTo(ExpectedValue);
    }

    /// <summary>Rejects incomplete chunks.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsMissingValues() =>
        await Assert.That(static () => ParquetPages.Decode([], IntegerType, 0, false, 0, 1, default)).Throws<FormatException>();

    /// <summary>Reads repeated pages.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsTwoPages()
    {
        var page = Convert.FromHexString("1500150815082C150215001506150600002A000000");
        var data = new byte[page.Length + page.Length];
        page.CopyTo(data, 0);
        page.CopyTo(data, page.Length);
        var values = ParquetPages.Decode(data, IntegerType, 0, false, 0, data.Length / page.Length, default);
        await Assert.That(values.Length).IsEqualTo(data.Length / page.Length);
    }

    /// <summary>Honors cancellation.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task CancelsBeforeHeader()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => ParquetPages.Decode([0], IntegerType, 0, false, 0, 1, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Decodes independent physical wire fixtures.</summary>
    /// <param name="hex">Compact page bytes.</param>
    /// <param name="optional">Whether definition levels exist.</param>
    /// <param name="codec">Compression codec.</param>
    /// <param name="count">Row count.</param>
    /// <param name="defined">Expected non-null values.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("1500151415142C150415001506150600000200000003012A000000", true, 0, 2, 1)]
    [Arguments("15061508150C5C150215001502150015001500110000040C2A000000", false, 1, 1, 1)]
    [Arguments("1506150815085C1502150015021500150015001200002A000000", false, 1, 1, 1)]
    [Arguments("1506150C150C5C15041502150415001504150012000003012A000000", true, 1, 2, 1)]
    [Arguments("1506150415045C15041504150415001504150000000400", true, 1, 2, 0)]
    [Arguments("15001508150C2C15021500150615060000040C2A000000", false, 1, 1, 1)]
    [Arguments("1504150815084C1502150000002A0000001500150615062C15021510150615060000010200", false, 0, 1, 1)]
    [Arguments("1504150815084C1502150400002A0000001500150615062C15021504150615060000010200", false, 0, 1, 1)]
    public async Task ReadsFixtures(string hex, bool optional, int codec, int count, int defined)
    {
        var values = ParquetPages.Decode(Convert.FromHexString(hex), IntegerType, 0, optional, codec, count, default);
        await Assert.That(values.Length).IsEqualTo(count);
        var actual = 0;
        foreach (var value in values)
        {
            if (value is null)
            {
                continue;
            }

            actual++;
            await Assert.That(value).IsEqualTo(ExpectedValue);
        }

        await Assert.That(actual).IsEqualTo(defined);
    }

    /// <summary>Rejects malformed physical wire fixtures.</summary>
    /// <param name="hex">Compact page bytes.</param>
    /// <param name="optional">Whether definition levels exist.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("1500150A150A2C150215001506150600000100000080", true)]
    [Arguments("1506150815085C150215001502150015001500150000002A000000", false)]
    [Arguments("1504150015004C150115000000", false)]
    [Arguments("1504150015004C158280801015000000", false)]
    [Arguments("00", false)]
    [Arguments("1100", false)]
    [Arguments("15001500150000", false)]
    [Arguments("15021500150000", false)]
    [Arguments("15001501150000", false)]
    [Arguments("15001500150100", false)]
    [Arguments("15001500150200", false)]
    [Arguments("1500150015002C15011500150615060000", false)]
    [Arguments("1500150015002C15041500150615060000", false)]
    [Arguments("1500150015002C15021506150615060000", false)]
    [Arguments("1500150015002C15021510150615060000", false)]
    [Arguments("1500150015002C15021500150015060000", true)]
    [Arguments("1500150015002C15021500150615060000", true)]
    [Arguments("1500150815082C15021500150615060000FFFFFFFF", true)]
    [Arguments("1500150815082C1502150015061506000001000000", true)]
    [Arguments("1504150015004C150015060000", false)]
    [Arguments("1504150015004C1500150000001504150015004C150015000000", false)]
    [Arguments("1500150815082C150215001506150600002A0000001504150015004C150015000000", false)]
    [Arguments("1504150815084C1502150000002A0000001500150615062C15021510150615060000010201", false)]
    [Arguments("1506150015005C1502150015021500150015020000", false)]
    [Arguments("1506150015005C1502150015021500150115000000", true)]
    [Arguments("1506150015005C1502150015021500150215000000", true)]
    [Arguments("1506150015045C15021500150215001504150000000200", true)]
    [Arguments("1506150415045C15021500150215001504150000000200", false)]
    [Arguments("1500150A15082C150215001506150600002A000000", false)]
    public async Task RejectsFixtures(string hex, bool optional) =>
        await Assert.That(() => ParquetPages.Decode(Convert.FromHexString(hex), IntegerType, 0, optional, 0, 1, default)).Throws<FormatException>();

    /// <summary>Bounds allocations and codec identifiers.</summary>
    /// <param name="count">Requested values.</param>
    /// <param name="codec">Codec identifier.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(-1, 0)]
    [Arguments(16_777_217, 0)]
    [Arguments(0, -1)]
    [Arguments(0, 3)]
    public async Task BoundsArguments(int count, int codec) =>
        await Assert.That(() => ParquetPages.Decode([], IntegerType, 0, false, codec, count, default)).Throws<FormatException>();

    /// <summary>Rejects null inputs.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RejectsNulls()
    {
        await Assert.That(static () => ParquetPages.Decode(null!, IntegerType, 0, false, 0, 0, default)).Throws<ArgumentNullException>();
        await Assert.That(static () => ParquetPages.Decode([], null!, 0, false, 0, 0, default)).Throws<ArgumentNullException>();
    }

    /// <summary>Reads validated and compressed integer pages.</summary>
    /// <param name="hex">Page header and body.</param>
    /// <param name="codec">Compression codec.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("15001508150815F3BEA393021C150215001506150600002A000000", 0)]
    [Arguments("1500150815362C150215001506150600001F8B0800000000000003010400FBFF2A0000004690CBEE04000000", 2)]
    [Arguments("1500150A150A2C1502150A1506150600008001040154", 0)]
    [Arguments("1500150815082C150215121506150600002A000000", 0)]
    public async Task ReadsEncodedInteger(string hex, int codec)
    {
        var values = ParquetPages.Decode(Convert.FromHexString(hex), IntegerType, 0, false, codec, 1, default);
        await Assert.That(values[0]).IsEqualTo(ExpectedValue);
    }

    /// <summary>Preserves the physical width of an INT64 delta page.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ReadsLongDelta()
    {
        var page = Convert.FromHexString("1500150A150A2C1502150A1506150600008001040154");
        var values = ParquetPages.Decode(page, "INT64", 0, false, 0, 1, default);
        await Assert.That(values[0]).IsEqualTo((long)ExpectedValue);
    }

    /// <summary>Rejects corrupt checksums, incompatible types, extra data and missing values.</summary>
    /// <param name="hex">Malformed page.</param>
    /// <param name="type">Physical type.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments("15001508150815001C150215001506150600002A000000", IntegerType)]
    [Arguments("1500150A150A2C1502150A1506150600008001040154", "FLOAT")]
    [Arguments("1500150C150C2C1502150A150615060000800104015400", IntegerType)]
    [Arguments("1500150A150A2C1502150A1506150600008001040000", IntegerType)]
    public async Task RejectsMalformedEncoding(string hex, string type) =>
        await Assert.That(() => ParquetPages.Decode(Convert.FromHexString(hex), type, 0, false, 0, 1, default)).Throws<FormatException>();
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks the independent wire representation of simple ORC exports.</summary>
public sealed class OrcExportWireTests
{
    /// <summary>Maximum rows per stripe for this fixture.</summary>
    private const int StripeRows = 16;

    /// <summary>One-byte protobuf varint limit.</summary>
    private const int VarintLimit = 128;

    /// <summary>ORC header size in bytes.</summary>
    private const int HeaderLength = 3;

    /// <summary>Root STRUCT descriptor with child one and field name v.</summary>
    private const string StructType = "2207080C10011A0176";

    /// <summary>INT type descriptor.</summary>
    private const string IntegerType = "22020803";

    /// <summary>PRESENT stream descriptor for column one with two bytes.</summary>
    private const string PresentDescriptor = "0A06080010011802";

    /// <summary>DATA stream descriptor for column one with three bytes.</summary>
    private const string DataDescriptor = "0A06080110011803";

    /// <summary>Checks literal integer and presence runs, uncompressed framing and schema bytes.</summary>
    /// <param name="hasNull">Whether to include a null row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritesLiteralRunsAndDescriptors(bool hasNull)
    {
        const int magnitude = 2;
        object?[][] rows = hasNull ? [[1], [null], [-magnitude]] : [[1], [magnitude]];
        OrcColumn[] columns = [new("v", OrcColumnKind.Int)];
        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, columns, rows.ToAsyncEnumerable(), StripeRows, CancellationToken.None);
        var file = stream.ToArray();
        await Assert.That(Convert.ToHexString(file, 0, HeaderLength)).IsEqualTo("4F5243");

        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(1);
        await Assert.That(metadata.RowCount).IsEqualTo((ulong)rows.Length);
        var stripe = metadata.Stripes[0];
        await Assert.That(stripe.Offset).IsEqualTo((ulong)HeaderLength);
        await Assert.That(stripe.IndexLength).IsEqualTo(0UL);
        var dataOffset = checked((int)stripe.Offset);
        var dataLength = checked((int)stripe.DataLength);
        var stripeFooterOffset = dataOffset + dataLength;
        var stripeFooterLength = checked((int)stripe.FooterLength);
        var data = Convert.ToHexString(file, dataOffset, dataLength);
        await Assert.That(data).IsEqualTo(hasNull ? "FFA0FE0203" : "FE0204");
        var stripeFooter = Convert.ToHexString(file, stripeFooterOffset, stripeFooterLength);
        await Assert.That(stripeFooter.Contains(PresentDescriptor, StringComparison.Ordinal)).IsEqualTo(hasNull);
        await Assert.That(stripeFooter).Contains(DataDescriptor);

        var footerOffset = stripeFooterOffset + stripeFooterLength;
        var postscriptLength = file[^1];
        var postscriptOffset = file.Length - 1 - postscriptLength;
        var footerLength = postscriptOffset - footerOffset;
        await Assert.That(footerLength < VarintLimit).IsTrue();
        var footer = Convert.ToHexString(file, footerOffset, footerLength);
        await Assert.That(footer).Contains(StructType);
        await Assert.That(footer).Contains(IntegerType);
        var postscript = Convert.ToHexString(file, postscriptOffset, postscriptLength);
        var expectedPostscript = $"08{footerLength.ToString("X2", CultureInfo.InvariantCulture)}10002000200C82F403034F5243";
        await Assert.That(postscript).IsEqualTo(expectedPostscript);
        await Assert.That(stream.CanWrite).IsTrue();
    }
}

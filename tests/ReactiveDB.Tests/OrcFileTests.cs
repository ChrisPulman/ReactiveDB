// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Independent byte fixtures for the managed ORC footer reader.</summary>
public sealed class OrcFileTests
{
    /// <summary>Reads a real empty uncompressed ORC footer with a STRUCT root.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsEmptyFile()
    {
        var file = Convert.FromHexString("4F52432202080C30000806100004");
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(0);
        await Assert.That(metadata.Types.Count).IsEqualTo(1);
        const int structKind = 12;
        await Assert.That(metadata.Types[0].Kind).IsEqualTo(structKind);
    }

    /// <summary>Reads stripe offsets, lengths and row counts from serialized protobuf.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsStripeMetadata()
    {
        var file = Convert.FromHexString("4F5243001A0A080310001800200128022202080C30020812100004");
        var metadata = OrcFile.ReadMetadata(file);
        const ulong rowCount = 2;
        const ulong stripeOffset = 3;
        await Assert.That(metadata.RowCount).IsEqualTo(rowCount);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(1);
        await Assert.That(metadata.Stripes[0].Offset).IsEqualTo(stripeOffset);
        await Assert.That(metadata.Stripes[0].FooterLength).IsEqualTo(1UL);
    }

    /// <summary>Rejects unsupported compression explicitly rather than parsing compressed protobuf.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsUnknownCompression()
    {
        var file = Convert.FromHexString("4F52432202080C30000806100604");
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects invalid headers, lengths, protobuf tails, row counts and type kinds.</summary>
    /// <param name="encoded">Independent hexadecimal file fixture.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("4E4F5400")]
    [Arguments("4F524300")]
    [Arguments("4F5243FF")]
    [Arguments("4F5243087F02")]
    [Arguments("4F5243088002")]
    [Arguments("4F52432202080C30010806100004")]
    [Arguments("4F52432202081330000806100004")]
    [Arguments("4F5243001A0A080210001800200128022202080C30020812100004")]
    public async Task RejectsMalformedFiles(string encoded)
    {
        var bytes = Convert.FromHexString(encoded);
        await Assert.That(() => OrcFile.ReadMetadata(bytes)).Throws<FormatException>();
    }

    /// <summary>Rejects encrypted footer metadata before decoding its contents.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsEncryption()
    {
        var file = Convert.FromHexString("4F52432202080C300052000808100004");
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<NotSupportedException>();
    }

    /// <summary>Reads both protobuf encodings of child identifiers and UTF-8 field names.</summary>
    /// <param name="root">Serialized root type.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("080C10011A0178")]
    [Arguments("080C1201011A0178")]
    public async Task ReadsCompoundTypes(string root)
    {
        const int typeCount = 2;
        var type = Convert.FromHexString(root);
        var footer = Convert.FromHexString($"22{type.Length.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)}{root}220208033000");
        var metadata = OrcFile.ReadMetadata(FileWithFooter(footer));
        await Assert.That(metadata.Types.Count).IsEqualTo(typeCount);
        await Assert.That(metadata.Types[0].Children[0]).IsEqualTo(1UL);
        await Assert.That(metadata.Types[0].FieldNames[0]).IsEqualTo("x");
    }

    /// <summary>Rejects malformed type graphs, names and protobuf wire encodings.</summary>
    /// <param name="encoded">Serialized footer bytes.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("2200")]
    [Arguments("2205080C1A01FF")]
    [Arguments("2207080C10001A0178")]
    [Arguments("2207080C10021A0178")]
    [Arguments("2204080C1001")]
    [Arguments("2207080C10011A01782202080A")]
    [Arguments("2207080C10011A01782202080B")]
    [Arguments("2202080A")]
    [Arguments("2202080B")]
    [Arguments("00")]
    [Arguments("0B")]
    [Arguments("0A7F")]
    [Arguments("0A")]
    [Arguments("08FFFFFFFFFFFFFFFFFF02")]
    [Arguments("08FFFFFFFFFFFFFFFFFFFF")]
    [Arguments("2000")]
    [Arguments("22020A00")]
    public async Task RejectsInvalidFooter(string encoded)
    {
        var file = FileWithFooter(Convert.FromHexString(encoded));
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Skips unknown fixed-width fields while retaining valid metadata.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsUnknownFixedFields()
    {
        var footer = Convert.FromHexString("2202080C3000A1060000000000000000AD0600000000");
        var metadata = OrcFile.ReadMetadata(FileWithFooter(footer));
        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
        await Assert.That(metadata.Types.Count).IsEqualTo(1);
    }

    /// <summary>Validates optional postscript magic and tail boundaries.</summary>
    /// <param name="postscript">Serialized postscript.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("0806100082F40303424144")]
    [Arguments("08061000287F")]
    [Arguments("0806100000")]
    public async Task RejectsInvalidPostscript(string postscript)
    {
        var footer = Convert.FromHexString("2202080C3000");
        var post = Convert.FromHexString(postscript);
        byte[] file = [.. "ORC"u8, .. footer, .. post, checked((byte)post.Length)];
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<FormatException>();
    }

    /// <summary>Accepts the final legal varint byte without overflowing the unsigned accumulator.</summary>
    /// <param name="encoded">Unknown field followed by a valid empty root.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("A006FFFFFFFFFFFFFFFFFF012202080C3000")]
    [Arguments("A006808080808080808080002202080C3000")]
    public async Task ReadsTenByteVarints(string encoded)
    {
        var metadata = OrcFile.ReadMetadata(FileWithFooter(Convert.FromHexString(encoded)));
        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
        await Assert.That(metadata.Types.Count).IsEqualTo(1);
    }

    /// <summary>Constructs uncompressed file framing around independent protobuf footer bytes.</summary>
    /// <param name="footer">Serialized footer.</param>
    /// <returns>Complete ORC file.</returns>
    private static byte[] FileWithFooter(byte[] footer)
    {
        const byte footerLengthTag = 0x08;
        const byte compressionTag = 0x10;
        const byte postscriptLength = 0x04;
        return [.. "ORC"u8, .. footer, footerLengthTag, checked((byte)footer.Length), compressionTag, 0, postscriptLength];
    }
}

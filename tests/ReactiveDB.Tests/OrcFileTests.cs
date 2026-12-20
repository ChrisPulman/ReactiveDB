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

    /// <summary>Rejects compression explicitly rather than parsing compressed protobuf.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsCompression()
    {
        var file = Convert.FromHexString("4F52432202080C30000806100104");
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
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Licensed under the MIT license.
namespace ReactiveDB.Tests;

/// <summary>Independent byte fixtures for the managed ORC footer reader.</summary>
public sealed class OrcFileTests
{
    /// <summary>Reads a real empty uncompressed ORC footer with a STRUCT root.</summary>
    [Test]
    public async Task ReadsEmptyFile()
    {
        byte[] file = [79, 82, 67, 34, 2, 8, 12, 48, 0, 8, 6, 16, 0, 4];
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.RowCount).IsEqualTo(0UL);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(0);
        await Assert.That(metadata.Types.Count).IsEqualTo(1);
        await Assert.That(metadata.Types[0].Kind).IsEqualTo(12);
    }

    /// <summary>Reads stripe offsets, lengths and row counts from serialized protobuf.</summary>
    [Test]
    public async Task ReadsStripeMetadata()
    {
        byte[] file = [79, 82, 67, 0, 26, 10, 8, 3, 16, 0, 24, 0, 32, 1, 40, 2, 34, 2, 8, 12, 48, 2, 8, 18, 16, 0, 4];
        var metadata = OrcFile.ReadMetadata(file);
        await Assert.That(metadata.RowCount).IsEqualTo(2UL);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(1);
        await Assert.That(metadata.Stripes[0].Offset).IsEqualTo(3UL);
        await Assert.That(metadata.Stripes[0].FooterLength).IsEqualTo(1UL);
    }

    /// <summary>Rejects compression explicitly rather than parsing compressed protobuf.</summary>
    [Test]
    public async Task RejectsCompression()
    {
        byte[] file = [79, 82, 67, 34, 2, 8, 12, 48, 0, 8, 6, 16, 1, 4];
        await Assert.That(() => OrcFile.ReadMetadata(file)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects truncated and malformed tails.</summary>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task RejectsMalformedFiles(int fixture)
    {
        byte[] bytes = fixture switch
        {
            0 => [79, 82, 67, 255],
            1 => [79, 82, 67, 8, 127, 2],
            _ => [79, 82, 67, 8, 128, 2],
        };
        await Assert.That(() => OrcFile.ReadMetadata(bytes)).Throws<FormatException>();
    }
}

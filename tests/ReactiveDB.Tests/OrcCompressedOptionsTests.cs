// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed ORC writer option validation and uncompressed compatibility.</summary>
public sealed class OrcCompressedOptionsTests
{
    /// <summary>Smallest supported compression block size.</summary>
    private const int MinimumBlock = 1_024;

    /// <summary>Largest supported compression block size.</summary>
    private const int MaximumBlock = 4_194_304;

    /// <summary>Default compression block size.</summary>
    private const int DefaultBlock = 262_144;

    /// <summary>Default row limit for each stripe.</summary>
    private const int DefaultStripe = 256;

    /// <summary>First stripe limit beyond the writer's supported range.</summary>
    private const int ExcessiveStripe = 1_000_001;

    /// <summary>Undefined compression code beyond the supported values.</summary>
    private const int UnknownCompression = 6;

    /// <summary>A negative value in the compatibility fixture.</summary>
    private const int NegativeValue = -2;

    /// <summary>Input columns shared by the test cases.</summary>
    private static readonly OrcColumn[] Columns = [new("value", OrcColumnKind.Int)];

    /// <summary>Null options fail synchronously before writing.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsNullOptions()
    {
        await using var output = new MemoryStream();
        await Assert.That(() => { _ = OrcFile.WriteAsync(output, Columns, AsyncEnumerable.Empty<object?[]>(), (OrcWriteOptions)null!, CancellationToken.None); }).Throws<ArgumentNullException>();
        await Assert.That(output.Length).IsEqualTo(0L);
        await Assert.That(output.CanWrite).IsTrue();
    }

    /// <summary>Undefined compression values fail synchronously before writing.</summary>
    /// <param name="compression">Invalid compression code.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(UnknownCompression)]
    public async Task RejectsUnsupportedCompression(int compression)
    {
        await using var output = new MemoryStream();
        var options = new OrcWriteOptions { Compression = (OrcCompression)compression };
        await Assert.That(() => { _ = OrcFile.WriteAsync(output, Columns, AsyncEnumerable.Empty<object?[]>(), options, CancellationToken.None); }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Block sizes outside the supported inclusive bounds fail synchronously.</summary>
    /// <param name="blockSize">Invalid block size.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(0)]
    [Arguments(MinimumBlock - 1)]
    [Arguments(MaximumBlock + 1)]
    public async Task RejectsInvalidBlockSize(int blockSize)
    {
        await using var output = new MemoryStream();
        var options = new OrcWriteOptions { BlockSize = blockSize };
        await Assert.That(() => { _ = OrcFile.WriteAsync(output, Columns, AsyncEnumerable.Empty<object?[]>(), options, CancellationToken.None); }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Stripe sizes outside the existing writer bounds fail synchronously.</summary>
    /// <param name="stripeRows">Invalid row limit.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(0)]
    [Arguments(ExcessiveStripe)]
    public async Task RejectsInvalidStripeSize(int stripeRows)
    {
        await using var output = new MemoryStream();
        var options = new OrcWriteOptions { StripeRows = stripeRows };
        await Assert.That(() => { _ = OrcFile.WriteAsync(output, Columns, AsyncEnumerable.Empty<object?[]>(), options, CancellationToken.None); }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Default and explicitly uncompressed options preserve legacy bytes and stripe sizing.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UncompressedOptionsMatchExistingOverloads()
    {
        object?[][] rows = [[1], [null], [NegativeValue]];
        var options = new OrcWriteOptions();
        await Assert.That(options.Compression).IsEqualTo(OrcCompression.None);
        await Assert.That(options.BlockSize).IsEqualTo(DefaultBlock);
        await Assert.That(options.StripeRows).IsEqualTo(DefaultStripe);
        await using var legacy = new MemoryStream();
        await using var configured = new MemoryStream();
        await OrcFile.WriteAsync(legacy, Columns, rows.ToAsyncEnumerable(), CancellationToken.None);
        await OrcFile.WriteAsync(configured, Columns, rows.ToAsyncEnumerable(), options, CancellationToken.None);
        await Assert.That(Convert.ToHexString(configured.ToArray())).IsEqualTo(Convert.ToHexString(legacy.ToArray()));

        await using var minimumBlock = new MemoryStream();
        await OrcFile.WriteAsync(minimumBlock, Columns, rows.ToAsyncEnumerable(), new OrcWriteOptions { BlockSize = MinimumBlock }, CancellationToken.None);
        await Assert.That(Convert.ToHexString(minimumBlock.ToArray())).IsEqualTo(Convert.ToHexString(legacy.ToArray()));

        await using var legacyStripes = new MemoryStream();
        await using var configuredStripes = new MemoryStream();
        await OrcFile.WriteAsync(legacyStripes, Columns, rows.ToAsyncEnumerable(), 1, CancellationToken.None);
        var separate = new OrcWriteOptions { Compression = OrcCompression.None, BlockSize = MaximumBlock, StripeRows = 1 };
        await OrcFile.WriteAsync(configuredStripes, Columns, rows.ToAsyncEnumerable(), separate, CancellationToken.None);
        await Assert.That(Convert.ToHexString(configuredStripes.ToArray())).IsEqualTo(Convert.ToHexString(legacyStripes.ToArray()));
        await Assert.That(legacyStripes.CanWrite).IsTrue();
        await Assert.That(configuredStripes.CanWrite).IsTrue();
    }
}

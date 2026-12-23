// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks asynchronous ORC metadata validation and caller stream ownership on failures.</summary>
public sealed class OrcBatchMetadataFailureTests
{
    /// <summary>Independent valid empty ORC fixture.</summary>
    private const string EmptyFile = "4F52432202080C30000806100004";

    /// <summary>Both overloads reject null streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullStreamsAreRejected()
    {
        await Assert.That(static async () => await OrcFile.ReadMetadataAsync(null!)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await OrcFile.ReadMetadataAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Pre-cancellation does not close the input stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationLeavesCallerStreamOpen()
    {
        await using var stream = new MemoryStream(Convert.FromHexString(EmptyFile));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await OrcFile.ReadMetadataAsync(stream, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Invalid and truncated physical metadata propagates format errors without closing the input.</summary>
    /// <param name="hex">Independent malformed bytes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("4E4F5400")]
    [Arguments("4F524300")]
    [Arguments("4F5243FF")]
    [Arguments("4F52432202080C300008061000")]
    public async Task MalformedMetadataLeavesStreamOpen(string hex)
    {
        await using var stream = new MemoryStream(Convert.FromHexString(hex));
        await Assert.That(async () => await OrcFile.ReadMetadataAsync(stream, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Unsupported footer compression remains an explicit error and preserves ownership.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedCompressionLeavesStreamOpen()
    {
        await using var stream = new MemoryStream(Convert.FromHexString("4F52432202080C30000806100304"));
        await Assert.That(async () => await OrcFile.ReadMetadataAsync(stream)).Throws<NotSupportedException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Nonseekable inputs are rejected before footer traversal without being disposed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonseekableInputLeavesStreamOpen()
    {
        await using var stream = new NonseekableStream(Convert.FromHexString(EmptyFile));
        await Assert.That(async () => await OrcFile.ReadMetadataAsync(stream)).Throws<NotSupportedException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Models a readable stream that cannot seek to the footer.</summary>
    /// <param name="bytes">Fixture content.</param>
    private sealed class NonseekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        /// <inheritdoc />
        public override bool CanSeek => false;
    }
}

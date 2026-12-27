// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Checks malformed encryption framing and metadata at the format boundary.</summary>
public sealed class ParquetEncryptionWireValidationTests
{
    /// <summary>Footer length followed by trailing magic.</summary>
    private const int TrailerBytes = sizeof(int) * 2;

    /// <summary>Public test credential.</summary>
    private static readonly byte[] Key = new byte[16];

    /// <summary>Requires one well-formed algorithm, a file identity and consistent prefix storage.</summary>
    /// <param name="hex">Compact FileCryptoMetaData.</param>
    /// <param name="emptyPrefix">Whether the host explicitly supplies an empty prefix.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("1C0000", false)]
    [Arguments("1C1C000000", false)]
    [Arguments("1C1C18015018014911000000", false)]
    [Arguments("1C1C28014911000000", false)]
    [Arguments("1C1C28014911000000", true)]
    [Arguments("1C1C11280149000000", false)]
    public async Task RejectsMalformedAlgorithm(string hex, bool emptyPrefix)
    {
        await using var input = FileWithFooter(Convert.FromHexString(hex));
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key, AadPrefix = emptyPrefix ? ReadOnlyMemory<byte>.Empty : (ReadOnlyMemory<byte>?)null };
        await using var rows = Parquet.ReadEncryptedAsync(input, options, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<CryptographicException>();
    }

    /// <summary>Names an unsupported algorithm before any rows are exposed.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsUnknownAlgorithm()
    {
        await using var input = FileWithFooter(Convert.FromHexString("1C3C000000"));
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key };
        await using var rows = Parquet.ReadEncryptedAsync(input, options, CancellationToken.None).GetAsyncEnumerator();
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<NotSupportedException>();
        await Assert.That(error!.Message).StartsWith("ParquetEncryptionUnsupported:");
    }

    /// <summary>Preserves ordinary footer-framing diagnostics when no encryption is requested.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PlaintextTrailingFooterReportsFormatError()
    {
        await using var input = FileWithFooter(Convert.FromHexString("0001"), false);
        await using var rows = Parquet.ReadAsync(input, CancellationToken.None).GetAsyncEnumerator();
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Invalid Parquet footer encryption metadata or length.");
    }

    /// <summary>Accepts complete compact structures and clears their authenticated source.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CompactSuccessClearsSource()
    {
        byte[] bytes = [0];
        var fields = Parquet.ReadAuthenticatedCompact(bytes);
        await Assert.That(fields.Count).IsEqualTo(0);
        await Assert.That(bytes[0]).IsEqualTo((byte)0);
    }

    /// <summary>Rejects truncated or trailing compact bytes and clears their source.</summary>
    /// <param name="hex">Malformed or overlong compact structure.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("10")]
    [Arguments("0000")]
    public async Task CompactFailureClearsSource(string hex)
    {
        var bytes = Convert.FromHexString(hex);
        await Assert.That(() => Parquet.ReadAuthenticatedCompact(bytes)).Throws<CryptographicException>();
        await Assert.That(Array.TrueForAll(bytes, static value => value == 0)).IsTrue();
    }

    /// <summary>Accepts each supported host key size.</summary>
    /// <param name="length">AES credential length.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(16)]
    [Arguments(24)]
    [Arguments(32)]
    public async Task AcceptsHostKeySize(int length)
    {
        var key = new byte[length];
        await Assert.That(ParquetCrypto.ResolveKey(_ => key, ReadOnlyMemory<byte>.Empty).Length).IsEqualTo(length);
    }

    /// <summary>Rejects an invalid host key size without exposing its contents.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsInvalidHostKeySize() =>
        await Assert.That(static () => ParquetCrypto.ResolveKey(static _ => new byte[15], ReadOnlyMemory<byte>.Empty)).Throws<CryptographicException>();

    /// <summary>Rejects malformed footer signatures before reading their nonce.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsTruncatedSignature() =>
        await Assert.That(static () => ParquetCrypto.VerifySignature([], [], Key, [])).Throws<CryptographicException>();

    /// <summary>Rejects offsets and frame lengths outside the available module bytes.</summary>
    /// <param name="offset">Initial cursor.</param>
    /// <param name="length">Length prefix value.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(-1, 0)]
    [Arguments(1, 0)]
    [Arguments(0, -1)]
    [Arguments(0, ParquetCrypto.MaximumModuleBytes + ParquetCrypto.NonceSize + ParquetCrypto.TagSize + 1)]
    [Arguments(0, ParquetCrypto.NonceSize + ParquetCrypto.TagSize)]
    public async Task RejectsInvalidFrame(int offset, int length)
    {
        var frame = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(frame, length);
        await Assert.That(() => ReadFrame(frame, offset)).Throws<CryptographicException>();
    }

    /// <summary>Allows the last available invocation and rejects the next without wrapping.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EnforcesInvocationLimit()
    {
        var count = uint.MaxValue - 1;
        Parquet.ReserveEncryptionInvocation(ref count);
        await Assert.That(count).IsEqualTo(uint.MaxValue);
        await Assert.That(() => Parquet.ReserveEncryptionInvocation(ref count)).Throws<InvalidOperationException>();
        await Assert.That(count).IsEqualTo(uint.MaxValue);
    }

    /// <summary>Consumes a frame with a by-value cursor for assertion delegates.</summary>
    /// <param name="bytes">Wire frame.</param>
    /// <param name="offset">Initial cursor.</param>
    /// <returns>Payload length.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadFrame(byte[] bytes, int offset) => ParquetCrypto.TakeFrame(bytes, ref offset).Length;

    /// <summary>Wraps compact metadata in an encrypted-footer file envelope.</summary>
    /// <param name="footer">Compact FileCryptoMetaData.</param>
    /// <param name="encrypted">Whether the file envelope requires encrypted footer metadata.</param>
    /// <returns>A caller-owned input stream.</returns>
    private static MemoryStream FileWithFooter(byte[] footer, bool encrypted = true)
    {
        var magic = encrypted ? "PARE"u8 : "PAR1"u8;
        byte[] bytes = [.. magic, .. footer, .. new byte[sizeof(int)], .. magic];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(bytes.Length - TrailerBytes), footer.Length);
        return new(bytes, writable: false);
    }
}

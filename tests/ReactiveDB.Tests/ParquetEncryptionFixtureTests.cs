// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Reads Apache's independent Parquet Modular Encryption fixtures.</summary>
public sealed class ParquetEncryptionFixtureTests
{
    /// <summary>Name of the independently encrypted double column.</summary>
    private const string DoubleField = "double_field";

    /// <summary>Name of the independently encrypted float column.</summary>
    private const string FloatField = "float_field";

    /// <summary>Footer length and trailing magic size in bytes.</summary>
    private const int FooterTrailerBytes = sizeof(int) * 2;

    /// <summary>Distance from end of a file to the final byte in its footer module.</summary>
    private const int FooterAuthenticationByteFromEnd = FooterTrailerBytes + 1;

    /// <summary>Footer row groups field ID.</summary>
    private const int FooterRowGroupsField = 4;

    /// <summary>Plaintext-footer encryption algorithm metadata field ID.</summary>
    private const int FooterEncryptionAlgorithmField = 8;

    /// <summary>Row group column chunk list field ID.</summary>
    private const int RowGroupColumnsField = 1;

    /// <summary>Column chunk crypto metadata field ID.</summary>
    private const int ColumnChunkCryptoMetadataField = 8;

    /// <summary>Encrypted column metadata field ID.</summary>
    private const int EncryptedColumnMetadataField = 9;

    /// <summary>Column metadata data page offset field ID.</summary>
    private const int DataPageOffsetField = 9;

    /// <summary>Column metadata dictionary page offset field ID.</summary>
    private const int DictionaryPageOffsetField = 11;

    /// <summary>Algorithm parameters AAD prefix field ID.</summary>
    private const int AadPrefixField = 1;

    /// <summary>Algorithm parameters file unique ID field ID.</summary>
    private const int FileUniqueIdField = 2;

    /// <summary>Column crypto key identifier field ID.</summary>
    private const int ColumnKeyIdField = 2;

    /// <summary>Double column ordinal in Apache's fixture schema.</summary>
    private const int DoubleColumnOrdinal = 5;

    /// <summary>Offset of the nonce after a length-prefixed encrypted module frame.</summary>
    private const int FrameNonceOffset = sizeof(int);

    /// <summary>Rows written by Apache's parquet-testing fixture generator.</summary>
    private const int ExpectedFixtureRows = 50;

    /// <summary>Sanitized authentication failure prefix.</summary>
    private const string AuthenticationFailurePrefix = "ParquetAuthenticationFailed:";

    /// <summary>Sanitized missing-key failure prefix.</summary>
    private const string KeyRequiredPrefix = "ParquetKeyRequired:";

    /// <summary>Sanitized missing-digest failure prefix.</summary>
    private const string IntegrityRequiredPrefix = "ParquetIntegrityRequired:";

    /// <summary>Apache fixture with an encrypted footer.</summary>
    private const string EncryptedFooterGcm = "encrypt_columns_and_footer.parquet.encrypted";

    /// <summary>Apache fixture with a signed plaintext footer.</summary>
    private const string PlainFooterGcm = "encrypt_columns_plaintext_footer.parquet.encrypted";

    /// <summary>Apache AES-CTR fixture with an encrypted footer.</summary>
    private const string EncryptedFooterCtr = "encrypt_columns_and_footer_ctr.parquet.encrypted";

    /// <summary>Apache AES-CTR fixture with a signed plaintext footer.</summary>
    private const string PlainFooterCtr = "encrypt_columns_plaintext_footer_ctr.parquet.encrypted";

    /// <summary>Public test key protecting and signing footers.</summary>
    private static readonly byte[] FooterKey = "0123456789012345"u8.ToArray();

    /// <summary>Public test key protecting the double field.</summary>
    private static readonly byte[] DoubleKey = "1234567890123450"u8.ToArray();

    /// <summary>Public test key protecting the float field.</summary>
    private static readonly byte[] FloatKey = "1234567890123451"u8.ToArray();

    /// <summary>Reads encrypted-footer and signed-plaintext-footer fixtures with host-provided GCM keys.</summary>
    /// <param name="name">The independent GCM fixture.</param>
    /// <param name="token">Test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EncryptedFooterGcm)]
    [Arguments(PlainFooterGcm)]
    public async Task ReadsGcmFixtureWithHostKeys(string name, CancellationToken token)
    {
        await using var stream = await OpenAsync(name, token);
        var rows = await Parquet.ReadEncryptedAsync(stream, Options(), token).ToArrayAsync(token);

        await Assert.That(rows.Length).IsEqualTo(ExpectedFixtureRows);
        await Assert.That(rows[0].ContainsKey(DoubleField)).IsTrue();
        await Assert.That(rows[0].ContainsKey(FloatField)).IsTrue();
        await Assert.That(rows[0][DoubleField]).IsEqualTo(0D);
        await Assert.That(rows[0][FloatField]).IsEqualTo(0F);
    }

    /// <summary>Requires a host key before yielding rows from either GCM footer mode.</summary>
    /// <param name="name">The independent GCM fixture.</param>
    /// <param name="token">Test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EncryptedFooterGcm)]
    [Arguments(PlainFooterGcm)]
    public async Task GcmFixtureWithoutKeysFailsBeforeFirstRow(string name, CancellationToken token)
    {
        await using var stream = await OpenAsync(name, token);
        await using var rows = Parquet.ReadAsync(stream, token).GetAsyncEnumerator(token);
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<InvalidOperationException>();

        await Assert.That(error!.Message).StartsWith(KeyRequiredPrefix);
    }

    /// <summary>Rejects a wrong GCM key before returning a row.</summary>
    /// <param name="name">The independent GCM fixture.</param>
    /// <param name="token">Test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EncryptedFooterGcm)]
    [Arguments(PlainFooterGcm)]
    public async Task GcmFixtureWithWrongKeyFailsBeforeFirstRow(string name, CancellationToken token)
    {
        await using var stream = await OpenAsync(name, token);
        await using var rows = Parquet.ReadEncryptedAsync(stream, new ParquetEncryptionReadOptions { KeyResolver = static _ => new byte[16] }, token).GetAsyncEnumerator(token);
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<CryptographicException>();

        await Assert.That(error!.Message).StartsWith(AuthenticationFailurePrefix);
    }

    /// <summary>Rejects a modified GCM footer or footer signature before returning a row.</summary>
    /// <param name="name">The independent GCM fixture.</param>
    /// <param name="token">Test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EncryptedFooterGcm)]
    [Arguments(PlainFooterGcm)]
    public async Task TamperedGcmFixtureFailsBeforeFirstRow(string name, CancellationToken token)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(FixtureDirectory(), name), token);
        bytes[^FooterAuthenticationByteFromEnd] ^= 0x01;
        await using var stream = new MemoryStream(bytes, writable: false);
        await using var rows = Parquet.ReadEncryptedAsync(stream, Options(), token).GetAsyncEnumerator(token);
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<CryptographicException>();

        await Assert.That(error!.Message).StartsWith(AuthenticationFailurePrefix);
    }

    /// <summary>Preflights an encrypted double page before yielding any rows.</summary>
    /// <param name="token">Test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TamperedGcmPageFailsBeforeFirstRow(CancellationToken token)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(FixtureDirectory(), PlainFooterGcm), token);
        var footerStart = FooterStart(bytes);
        var footerCursor = footerStart;
        var footer = ParquetCompact.Read(bytes, ref footerCursor);
        var groups = (List<object>)footer[FooterRowGroupsField];
        var columns = (List<object>)((Dictionary<int, object>)groups[0])[RowGroupColumnsField];
        var doubleChunk = (Dictionary<int, object>)columns[DoubleColumnOrdinal];
        var pageFrame = FirstEncryptedPageFrameOffset(footer, doubleChunk, DoubleColumnOrdinal);
        bytes[pageFrame + FrameNonceOffset] ^= 0x01;
        await using var stream = new MemoryStream(bytes, writable: false);
        await using var rows = Parquet.ReadEncryptedAsync(stream, Options(), token).GetAsyncEnumerator(token);
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<CryptographicException>();

        await Assert.That(error!.Message).StartsWith(AuthenticationFailurePrefix);
    }

    /// <summary>Rejects truncated GCM footer framing before returning a row.</summary>
    /// <param name="token">Test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TruncatedGcmFixtureFailsBeforeFirstRow(CancellationToken token)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(FixtureDirectory(), EncryptedFooterGcm), token);
        await using var stream = new MemoryStream(bytes.AsMemory(0, bytes.Length - sizeof(int)).ToArray(), writable: false);
        await using var rows = Parquet.ReadEncryptedAsync(stream, Options(), token).GetAsyncEnumerator(token);

        await Assert.That(async () => await rows.MoveNextAsync()).Throws<CryptographicException>();
    }

    /// <summary>Reads both AES-CTR fixtures when the caller supplies each pinned fixture digest.</summary>
    /// <param name="name">The AES-CTR fixture.</param>
    /// <param name="digestHex">Pinned SHA-256 from the provenance document.</param>
    /// <param name="token">Test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EncryptedFooterCtr, "789B85F6281D7140A972A6ED120BDB858EF7F00C7C8D4A2E090D890E24CEB62A")]
    [Arguments(PlainFooterCtr, "0B928EF6BB9B6D86980DC5025436FCEEC70D95F330FD50539CBF6327F44CF741")]
    public async Task ReadsCtrFixtureWithPinnedDigest(string name, string digestHex, CancellationToken token)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(FixtureDirectory(), name), token);
        await using var stream = new MemoryStream(bytes, writable: false);
        var options = Options(Convert.FromHexString(digestHex));
        var rows = await Parquet.ReadEncryptedAsync(stream, options, token).ToArrayAsync(token);

        await Assert.That(rows.Length).IsEqualTo(ExpectedFixtureRows);
        await Assert.That(rows[0][DoubleField]).IsEqualTo(0D);
        await Assert.That(rows[0][FloatField]).IsEqualTo(0F);
    }

    /// <summary>Requires a trusted digest for AES-CTR before reading either fixture.</summary>
    /// <param name="name">The AES-CTR fixture.</param>
    /// <param name="token">Test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EncryptedFooterCtr)]
    [Arguments(PlainFooterCtr)]
    public async Task CtrFixtureWithoutDigestFailsBeforeFirstRow(string name, CancellationToken token)
    {
        await using var stream = await OpenAsync(name, token);
        await using var rows = Parquet.ReadEncryptedAsync(stream, Options(), token).GetAsyncEnumerator(token);
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<InvalidOperationException>();

        await Assert.That(error!.Message).StartsWith(IntegrityRequiredPrefix);
    }

    /// <summary>Rejects a modified or truncated AES-CTR fixture when its original digest is supplied.</summary>
    /// <param name="name">The AES-CTR fixture.</param>
    /// <param name="digestHex">Pinned SHA-256 from the provenance document.</param>
    /// <param name="truncate">Whether to remove bytes instead of modifying one byte.</param>
    /// <param name="token">Test cancellation token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EncryptedFooterCtr, "789B85F6281D7140A972A6ED120BDB858EF7F00C7C8D4A2E090D890E24CEB62A", false)]
    [Arguments(PlainFooterCtr, "0B928EF6BB9B6D86980DC5025436FCEEC70D95F330FD50539CBF6327F44CF741", false)]
    [Arguments(EncryptedFooterCtr, "789B85F6281D7140A972A6ED120BDB858EF7F00C7C8D4A2E090D890E24CEB62A", true)]
    [Arguments(PlainFooterCtr, "0B928EF6BB9B6D86980DC5025436FCEEC70D95F330FD50539CBF6327F44CF741", true)]
    public async Task CtrFixtureChangedAfterPinFailsBeforeFirstRow(string name, string digestHex, bool truncate, CancellationToken token)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(FixtureDirectory(), name), token);
        if (truncate)
        {
            bytes = bytes.AsMemory(0, bytes.Length - sizeof(int)).ToArray();
        }
        else
        {
            bytes[sizeof(int)] ^= 0x01;
        }

        await using var stream = new MemoryStream(bytes, writable: false);
        await using var rows = Parquet.ReadEncryptedAsync(stream, Options(Convert.FromHexString(digestHex)), token).GetAsyncEnumerator(token);
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<CryptographicException>();

        await Assert.That(error!.Message).StartsWith(AuthenticationFailurePrefix);
    }

    /// <summary>Creates host options with the public test keys and optional trusted file digest.</summary>
    /// <param name="digest">Trusted SHA-256 for an AES-CTR fixture, when required.</param>
    /// <returns>Read options for the Apache fixture.</returns>
    private static ParquetEncryptionReadOptions Options(ReadOnlyMemory<byte>? digest = null) => new() { KeyResolver = ResolveKey, ExpectedFileSha256 = digest };

    /// <summary>Resolves the public key IDs documented by Apache parquet-testing.</summary>
    /// <param name="metadata">Opaque identifier from the fixture footer or column metadata.</param>
    /// <returns>The corresponding test key, or null for an unknown identifier.</returns>
    private static ReadOnlyMemory<byte>? ResolveKey(ReadOnlyMemory<byte> metadata) => Encoding.ASCII.GetString(metadata.Span) switch
    {
        "kf" => FooterKey,
        "kc1" => DoubleKey,
        "kc2" => FloatKey,
        _ => (ReadOnlyMemory<byte>?)null,
    };

    /// <summary>Finds the pinned binary fixture directory in the source tree.</summary>
    /// <returns>Absolute fixture directory path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string FixtureDirectory() => MalformedInputHarness.Fixtures("ParquetEncryption");

    /// <summary>Computes the first footer byte from the standard footer length trailer.</summary>
    /// <param name="bytes">The complete Parquet fixture bytes.</param>
    /// <returns>The footer start offset.</returns>
    private static int FooterStart(byte[] bytes)
    {
        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - FooterTrailerBytes, sizeof(int)));
        return checked(bytes.Length - footerLength - FooterTrailerBytes);
    }

    /// <summary>Decrypts the signed plaintext footer's encrypted double metadata to locate its first page frame.</summary>
    /// <param name="footer">Parsed signed plaintext footer.</param>
    /// <param name="chunk">Encrypted double column chunk.</param>
    /// <param name="columnOrdinal">Physical column ordinal for AAD.</param>
    /// <returns>First encrypted page header frame offset.</returns>
    private static int FirstEncryptedPageFrameOffset(Dictionary<int, object> footer, Dictionary<int, object> chunk, int columnOrdinal)
    {
        var algorithm = (Dictionary<int, object>)footer[FooterEncryptionAlgorithmField];
        var parameters = (Dictionary<int, object>)algorithm[1];
        var prefix = parameters.TryGetValue(AadPrefixField, out var prefixValue) ? (byte[])prefixValue : [];
        var fileId = (byte[])parameters[FileUniqueIdField];
        var fileAad = new byte[prefix.Length + fileId.Length];
        prefix.CopyTo(fileAad, 0);
        fileId.CopyTo(fileAad, prefix.Length);

        var crypto = (Dictionary<int, object>)chunk[ColumnChunkCryptoMetadataField];
        var keyMetadata = (byte[])((Dictionary<int, object>)crypto[ColumnKeyIdField])[ColumnKeyIdField];
        var key = ResolveKey(keyMetadata)!.Value;
        var encryptedMetadata = (byte[])chunk[EncryptedColumnMetadataField];
        var frameCursor = 0;
        var frame = ParquetCrypto.TakeFrame(encryptedMetadata, ref frameCursor);
        var aad = ParquetCrypto.ModuleAad(fileAad, ParquetModule.ColumnMetadata, 0, columnOrdinal);
        var plaintext = ParquetCrypto.Decrypt(frame, key.Span, aad);
        var columnMetadata = Parquet.ReadAuthenticatedCompact(plaintext);
        var dictionaryPageOffset = columnMetadata.TryGetValue(DictionaryPageOffsetField, out var dictionaryOffset)
            ? Convert.ToInt64(dictionaryOffset)
            : 0;
        var pageOffset = dictionaryPageOffset > 0 ? dictionaryPageOffset : Convert.ToInt64(columnMetadata[DataPageOffsetField]);
        return checked((int)pageOffset);
    }

    /// <summary>Opens one independent fixture as a caller-owned memory stream.</summary>
    /// <param name="name">Fixture file name.</param>
    /// <param name="token">Read cancellation token.</param>
    /// <returns>Fixture bytes in a seekable stream.</returns>
    private static async Task<MemoryStream> OpenAsync(string name, CancellationToken token)
    {
        var bytes = await File.ReadAllBytesAsync(Path.Combine(FixtureDirectory(), name), token);
        return new(bytes, writable: false);
    }
}

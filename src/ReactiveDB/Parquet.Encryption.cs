// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Authenticates Parquet encryption metadata and physical modules.</summary>
public static partial class Parquet
{
    /// <summary>Internal parsed state, outside the positive compact field identifier range.</summary>
    private const int EncryptionStateField = -1;

    /// <summary>Encryption algorithm in plaintext FileMetaData.</summary>
    private const int EncryptionAlgorithmField = 8;

    /// <summary>Signing key metadata in plaintext FileMetaData.</summary>
    private const int EncryptionFooterKeyField = 9;

    /// <summary>Key selection metadata in an encrypted ColumnChunk.</summary>
    private const int EncryptionColumnCryptoField = 8;

    /// <summary>Encrypted ColumnMetaData in a ColumnChunk.</summary>
    private const int EncryptionColumnMetadataField = 9;

    /// <summary>Offset of the Bloom filter in ColumnMetaData.</summary>
    private const int EncryptedBloomOffsetField = 14;

    /// <summary>Total length of the Bloom filter in ColumnMetaData.</summary>
    private const int EncryptedBloomLengthField = 15;

    /// <summary>Decodes exactly one authenticated compact structure and clears its source bytes.</summary>
    /// <param name="plaintext">Authenticated module data.</param>
    /// <returns>Validated compact fields.</returns>
    /// <exception cref="CryptographicException">Encrypted file validation failed.</exception>
    internal static Dictionary<int, object> ReadAuthenticatedCompact(byte[] plaintext)
    {
        try
        {
            var offset = 0;
            var metadata = ParquetCompact.Read(plaintext, ref offset);
            return offset == plaintext.Length ? metadata : throw ParquetCrypto.AuthenticationError();
        }
        catch (FormatException)
        {
            throw ParquetCrypto.AuthenticationError();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>Preflights page, index and Bloom modules before rows can be returned.</summary>
    /// <param name="source">Caller-owned input.</param>
    /// <param name="metadata">Authenticated footer.</param>
    /// <param name="footerStart">Exclusive end of the data region.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>A task that completes after authentication.</returns>
    /// <exception cref="CryptographicException">Encrypted file validation failed.</exception>
    internal static async ValueTask AuthenticateFileModulesAsync(
        Stream source,
        Dictionary<int, object> metadata,
        long footerStart,
        CancellationToken token)
    {
        try
        {
            foreach (var group in ReadList(metadata, ReadValue4))
            {
                foreach (var chunkValue in ReadList(ReadStruct(group), 1))
                {
                    token.ThrowIfCancellationRequested();
                    var chunk = ReadStruct(chunkValue);
                    if (GetEncryptedColumn(chunk) is not { } crypto)
                    {
                        continue;
                    }

                    var detail = ReadStruct(chunk.GetValueOrDefault(ReadValue3));
                    var (start, size) = ReadChunkBounds(detail, footerStart);
                    var data = await ReadEncryptedRegionAsync(source, start, size, footerStart, token).ConfigureAwait(false);
                    var pageReader = new ParquetEncryptedPages(crypto, HasDictionaryPage(detail));
                    var offset = 0;
                    while (offset < data.Length)
                    {
                        token.ThrowIfCancellationRequested();
                        var (_, body, _) = pageReader.Read(data, ref offset);
                        CryptographicOperations.ZeroMemory(body);
                    }

                    await AuthenticateIndexAsync(source, chunk, crypto, (ReadValue4, ReadValue5, ParquetModule.OffsetIndex), footerStart, token).ConfigureAwait(false);
                    await AuthenticateIndexAsync(source, chunk, crypto, (ReadValue6, ReadValue7, ParquetModule.ColumnIndex), footerStart, token).ConfigureAwait(false);
                    if (detail.ContainsKey(EncryptedBloomOffsetField))
                    {
                        await AuthenticateBloomAsync(source, detail, crypto, footerStart, token).ConfigureAwait(false);
                    }
                }
            }
        }
        catch (Exception exception) when (exception is FormatException or EndOfStreamException)
        {
            throw ParquetCrypto.AuthenticationError();
        }
    }

    /// <summary>Authenticates the Bloom filter header and bitset.</summary>
    /// <param name="source">Caller-owned input.</param>
    /// <param name="detail">Parsed column metadata.</param>
    /// <param name="crypto">Column crypto state.</param>
    /// <param name="footerStart">Exclusive end of the data region.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>A task that completes after authentication.</returns>
    /// <exception cref="CryptographicException">Encrypted file validation failed.</exception>
    internal static async ValueTask AuthenticateBloomAsync(
        Stream source,
        Dictionary<int, object> detail,
        ParquetEncryptedColumn crypto,
        long footerStart,
        CancellationToken token)
    {
        var start = ReadNumber(detail, EncryptedBloomOffsetField);
        var header = await ReadFramedModuleAsync(source, start, footerStart, token).ConfigureAwait(false);
        var offset = 0;
        var plaintext = ParquetCrypto.Decrypt(ParquetCrypto.TakeFrame(header, ref offset), crypto.GetKey().Span, crypto.Aad(ParquetModule.BloomHeader));
        var fields = ReadAuthenticatedCompact(plaintext);
        var bitset = await ReadFramedModuleAsync(source, start + header.Length, footerStart, token).ConfigureAwait(false);
        if (ReadNumber(fields, 1) != bitset.Length - ParquetCrypto.GcmOverhead
            || (detail.ContainsKey(EncryptedBloomLengthField) && ReadNumber(detail, EncryptedBloomLengthField) != header.Length + bitset.Length))
        {
            throw ParquetCrypto.AuthenticationError();
        }

        AuthenticateSingleModule(bitset, crypto, ParquetModule.BloomBitset);
    }

    /// <summary>Reads a bounded region before decrypting it.</summary>
    /// <param name="source">Caller-owned input.</param>
    /// <param name="start">The start offset.</param>
    /// <param name="size">The byte count.</param>
    /// <param name="footerStart">Exclusive end of the data region.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>The encrypted bytes.</returns>
    /// <exception cref="CryptographicException">Encrypted file validation failed.</exception>
    internal static async ValueTask<byte[]> ReadEncryptedRegionAsync(Stream source, long start, long size, long footerStart, CancellationToken token)
    {
        if (start < ReadValue4 || size < 0 || size > ReadMaximumChunkBytes || start > footerStart || size > footerStart - start)
        {
            throw ParquetCrypto.AuthenticationError();
        }

        var bytes = new byte[(int)size];
        source.Position = start;
        await source.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return bytes;
    }

    /// <summary>Checks for local encryption state on parsed metadata.</summary>
    /// <param name="metadata">Parsed footer.</param>
    /// <returns>Whether the footer is authenticated.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsEncryptedMetadata(Dictionary<int, object> metadata) => metadata.ContainsKey(EncryptionStateField);

    /// <summary>Retrieves the local encryption state for a column chunk.</summary>
    /// <param name="chunk">Parsed column chunk.</param>
    /// <returns>Encryption state when present.</returns>
    private static ParquetEncryptedColumn? GetEncryptedColumn(Dictionary<int, object> chunk) =>
        chunk.GetValueOrDefault(EncryptionStateField) as ParquetEncryptedColumn;

    /// <summary>Creates a framing error appropriate for the configured input.</summary>
    /// <param name="encrypted">Whether encryption is expected.</param>
    /// <param name="message">Plaintext framing detail.</param>
    /// <returns>The framing exception.</returns>
    private static Exception FooterError(bool encrypted, string message) =>
        encrypted ? ParquetCrypto.AuthenticationError() : new FormatException(message);

    /// <summary>Creates a page reader for an encrypted chunk.</summary>
    /// <param name="chunk">Parsed column chunk.</param>
    /// <returns>A reader when the chunk uses encryption.</returns>
    private static ParquetEncryptedPages? CreateEncryptedPageReader(Dictionary<int, object> chunk)
    {
        if (GetEncryptedColumn(chunk) is not { } column)
        {
            return null;
        }

        var detail = ReadStruct(chunk.GetValueOrDefault(ReadValue3));
        return new(column, HasDictionaryPage(detail));
    }

    /// <summary>Checks the column metadata for a nonzero dictionary page offset.</summary>
    /// <param name="detail">Parsed column metadata.</param>
    /// <returns>Whether there is a dictionary page.</returns>
    private static bool HasDictionaryPage(Dictionary<int, object> detail) =>
        detail.ContainsKey(ReadDictionaryOffsetField) && ReadNumber(detail, ReadDictionaryOffsetField) > 0;

    /// <summary>Authenticates a protected footer before using its schema and column metadata.</summary>
    /// <param name="footer">Footer bytes including any signature.</param>
    /// <param name="encrypted">Whether the PARE magic identified an encrypted footer.</param>
    /// <param name="options">Host encryption credentials.</param>
    /// <returns>Authenticated or ordinary plaintext metadata.</returns>
    /// <exception cref="CryptographicException">Encrypted file validation failed.</exception>
    /// <exception cref="FormatException">Ordinary footer metadata is invalid.</exception>
    private static Dictionary<int, object> ReadProtectedFooter(byte[] footer, bool encrypted, ParquetEncryptionReadOptions? options)
    {
        if (!encrypted && options is null)
        {
            return ReadFooterMetadata(footer, encrypted, options);
        }

        try
        {
            return ReadFooterMetadata(footer, encrypted, options);
        }
        catch (FormatException)
        {
            throw ParquetCrypto.AuthenticationError();
        }
    }

    /// <summary>Parses the footer and authenticates its metadata when it is protected.</summary>
    /// <param name="footer">Footer bytes including any signature.</param>
    /// <param name="encrypted">Whether the PARE magic identified an encrypted footer.</param>
    /// <param name="options">Host encryption credentials.</param>
    /// <returns>Validated file metadata.</returns>
    private static Dictionary<int, object> ReadFooterMetadata(byte[] footer, bool encrypted, ParquetEncryptionReadOptions? options)
    {
        var offset = 0;
        var metadata = ParquetCompact.Read(footer, ref offset);
        var algorithm = metadata.GetValueOrDefault(encrypted ? 1 : EncryptionAlgorithmField);
        if (!encrypted && algorithm is null)
        {
            ValidatePlainFooter(metadata, offset == footer.Length, options is not null);
            return metadata;
        }

        var footerKeyMetadata = ReadKeyMetadata(metadata, encrypted ? ReadValue2 : EncryptionFooterKeyField);
        var footerKey = ParquetCrypto.ResolveKey(options?.KeyResolver, footerKeyMetadata);
        var (fileAad, algorithmId) = ReadFileAad(ReadStruct(algorithm), options!.AadPrefix);
        var aad = ParquetCrypto.ModuleAad(fileAad, ParquetModule.Footer);
        if (encrypted)
        {
            metadata = ReadAuthenticatedCompact(DecryptSingleModule(footer, footerKey.Span, aad, offset));
        }
        else
        {
            ParquetCrypto.VerifySignature(footer.AsSpan(0, offset), footer.AsSpan(offset), footerKey.Span, aad);
        }

        var expectedDigest = RequireTrustedDigest(algorithmId, options.ExpectedFileSha256);
        var context = new ParquetEncryptionContext(options.KeyResolver, footerKeyMetadata, fileAad, algorithmId, expectedDigest);
        ReadEncryptedColumnMetadata(metadata, context, encrypted);
        metadata.Add(EncryptionStateField, context);
        return metadata;
    }

    /// <summary>Checks footer framing and prevents downgrade of an encryption-configured read.</summary>
    /// <param name="metadata">Parsed plaintext metadata.</param>
    /// <param name="complete">Whether there are no trailing footer bytes.</param>
    /// <param name="requiresEncryption">Whether the caller required encryption.</param>
    /// <exception cref="FormatException">Footer encryption flags or framing are inconsistent.</exception>
    private static void ValidatePlainFooter(Dictionary<int, object> metadata, bool complete, bool requiresEncryption)
    {
        if (requiresEncryption || !complete || metadata.ContainsKey(EncryptionFooterKeyField)
            || (metadata.GetValueOrDefault(ReadValue4) is List<object> groups && groups.Exists(HasEncryptedColumn)))
        {
            throw new FormatException("Invalid Parquet footer encryption metadata or length.");
        }
    }

    /// <summary>Requires a trusted digest when the file algorithm uses unauthenticated page bodies.</summary>
    /// <param name="algorithm">Authenticated file algorithm identifier.</param>
    /// <param name="digest">Digest supplied by the host.</param>
    /// <returns>A snapshot of the expected digest if supplied.</returns>
    /// <exception cref="InvalidOperationException">A required digest was omitted.</exception>
    /// <exception cref="CryptographicException">The digest size is invalid.</exception>
    private static byte[]? RequireTrustedDigest(ParquetEncryptionAlgorithm algorithm, ReadOnlyMemory<byte>? digest)
    {
        if (algorithm == ParquetEncryptionAlgorithm.AesGcmCtrV1 && digest is null)
        {
            throw new InvalidOperationException("ParquetIntegrityRequired: AES_GCM_CTR_V1 requires a trusted file SHA-256.");
        }

        if (digest is { Length: not SHA256.HashSizeInBytes })
        {
            throw ParquetCrypto.AuthenticationError();
        }

        return digest?.ToArray();
    }

    /// <summary>Verifies any externally trusted digest against the complete encrypted input.</summary>
    /// <param name="source">The input stream.</param>
    /// <param name="metadata">The authenticated footer and local encryption state.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>A task that completes after any required digest check.</returns>
    /// <exception cref="CryptographicException">The file differs from the trusted digest.</exception>
    private static async ValueTask VerifyFileDigestAsync(Stream source, Dictionary<int, object> metadata, CancellationToken token)
    {
        if (metadata.GetValueOrDefault(EncryptionStateField) is not ParquetEncryptionContext { ExpectedDigest: { } expected })
        {
            return;
        }

        source.Position = 0;
        var actual = await SHA256.HashDataAsync(source, token).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(expected, actual))
        {
            throw ParquetCrypto.AuthenticationError();
        }
    }

    /// <summary>Checks for encryption fields in a row group.</summary>
    /// <param name="group">Parsed row group value.</param>
    /// <returns>Whether the group declares encryption.</returns>
    private static bool HasEncryptedColumn(object group) =>
        group is Dictionary<int, object> row && row.GetValueOrDefault(1) is List<object> columns
        && columns.Exists(static column => column is Dictionary<int, object> chunk
            && (chunk.ContainsKey(EncryptionColumnCryptoField) || chunk.ContainsKey(EncryptionColumnMetadataField)));

    /// <summary>Builds file-level AAD and verifies the caller's expected prefix.</summary>
    /// <param name="algorithm">Parsed encryption algorithm union.</param>
    /// <param name="expectedPrefix">Optional expected prefix from the host.</param>
    /// <returns>The file AAD and algorithm.</returns>
    /// <exception cref="CryptographicException">Encrypted file validation failed.</exception>
    /// <exception cref="NotSupportedException">The algorithm identifier is unknown.</exception>
    private static (byte[] Aad, ParquetEncryptionAlgorithm Algorithm) ReadFileAad(
        Dictionary<int, object> algorithm,
        ReadOnlyMemory<byte>? expectedPrefix)
    {
        if (algorithm.Count != 1)
        {
            throw ParquetCrypto.AuthenticationError();
        }

        using var entries = algorithm.GetEnumerator();
        _ = entries.MoveNext();
        var choice = entries.Current;
        if (choice.Key is not (1 or ReadValue2))
        {
            throw new NotSupportedException("ParquetEncryptionUnsupported: unknown modular encryption algorithm.");
        }

        var parameters = ReadStruct(choice.Value);
        var prefix = ReadKeyMetadata(parameters, 1);
        var unique = ReadKeyMetadata(parameters, ReadValue2);
        if (unique.IsEmpty)
        {
            throw ParquetCrypto.AuthenticationError();
        }

        if (parameters.GetValueOrDefault(ReadValue3) is true)
        {
            if (!prefix.IsEmpty || expectedPrefix is not { IsEmpty: false } supplied)
            {
                throw ParquetCrypto.AuthenticationError();
            }

            prefix = supplied;
        }
        else if (expectedPrefix is { } expected && !expected.Span.SequenceEqual(prefix.Span))
        {
            throw ParquetCrypto.AuthenticationError();
        }

        var aad = new byte[checked(prefix.Length + unique.Length)];
        prefix.Span.CopyTo(aad);
        unique.Span.CopyTo(aad.AsSpan(prefix.Length));
        return (aad, (ParquetEncryptionAlgorithm)(choice.Key - 1));
    }

    /// <summary>Reads an optional binary crypto field.</summary>
    /// <param name="metadata">Parsed crypto structure.</param>
    /// <param name="field">Field identifier.</param>
    /// <returns>The field contents or empty bytes.</returns>
    private static ReadOnlyMemory<byte> ReadKeyMetadata(Dictionary<int, object> metadata, int field) =>
        metadata.TryGetValue(field, out var value)
            ? value as byte[] ?? throw ParquetCrypto.AuthenticationError()
            : ReadOnlyMemory<byte>.Empty;

    /// <summary>Authenticates all encrypted column metadata before the scan.</summary>
    /// <param name="metadata">Authenticated footer.</param>
    /// <param name="context">The file encryption context.</param>
    /// <param name="encryptedFooter">Whether the footer is encrypted.</param>
    private static void ReadEncryptedColumnMetadata(Dictionary<int, object> metadata, ParquetEncryptionContext context, bool encryptedFooter)
    {
        var groups = ReadList(metadata, ReadValue4);
        for (var groupIndex = 0; groupIndex < groups.Count; groupIndex++)
        {
            var group = ReadStruct(groups[groupIndex]);
            var chunks = ReadList(group, 1);
            for (var column = 0; column < chunks.Count; column++)
            {
                var chunk = ReadStruct(chunks[column]);
                ReadEncryptedChunkMetadata(chunk, context, groupIndex, column, encryptedFooter);
            }
        }
    }

    /// <summary>Authenticates separate column metadata and adds local encryption state.</summary>
    /// <param name="chunk">Parsed column chunk.</param>
    /// <param name="context">The file encryption context.</param>
    /// <param name="rowGroup">Physical group ordinal.</param>
    /// <param name="column">Physical column ordinal.</param>
    /// <param name="encryptedFooter">Whether the footer is encrypted.</param>
    /// <exception cref="CryptographicException">Encrypted file validation failed.</exception>
    private static void ReadEncryptedChunkMetadata(
        Dictionary<int, object> chunk,
        ParquetEncryptionContext context,
        int rowGroup,
        int column,
        bool encryptedFooter)
    {
        if (!chunk.TryGetValue(EncryptionColumnCryptoField, out var value))
        {
            if (chunk.ContainsKey(EncryptionColumnMetadataField))
            {
                throw ParquetCrypto.AuthenticationError();
            }

            return;
        }

        var state = CreateEncryptedColumn(chunk, ReadStruct(value), context, rowGroup, column);
        if (chunk.TryGetValue(EncryptionColumnMetadataField, out var encrypted))
        {
            var bytes = encrypted as byte[] ?? throw ParquetCrypto.AuthenticationError();
            var plaintext = DecryptSingleModule(bytes, state.GetKey().Span, state.Aad(ParquetModule.ColumnMetadata));
            chunk[ReadValue3] = ReadAuthenticatedCompact(plaintext);
        }
        else if (!state.UsesFooterKey || !encryptedFooter)
        {
            throw ParquetCrypto.AuthenticationError();
        }

        chunk.Add(EncryptionStateField, state);
    }

    /// <summary>Resolves the key selection and ordinal identity of an encrypted column.</summary>
    /// <param name="chunk">Column chunk metadata.</param>
    /// <param name="crypto">Key selection union.</param>
    /// <param name="context">File-level crypto context.</param>
    /// <param name="rowGroup">Physical row group ordinal.</param>
    /// <param name="column">Physical column ordinal.</param>
    /// <returns>The authenticated column definition.</returns>
    /// <exception cref="CryptographicException">Column encryption metadata is malformed.</exception>
    private static ParquetEncryptedColumn CreateEncryptedColumn(
        Dictionary<int, object> chunk,
        Dictionary<int, object> crypto,
        ParquetEncryptionContext context,
        int rowGroup,
        int column)
    {
        if (crypto.Count != 1 || rowGroup > short.MaxValue || column > short.MaxValue || chunk.ContainsKey(1))
        {
            throw ParquetCrypto.AuthenticationError();
        }

        using var entries = crypto.GetEnumerator();
        _ = entries.MoveNext();
        var mode = entries.Current;
        var keyMetadata = mode.Key switch
        {
            1 => context.FooterKeyMetadata,
            ReadValue2 => ReadKeyMetadata(ReadStruct(mode.Value), ReadValue2),
            _ => throw ParquetCrypto.AuthenticationError(),
        };
        return new(context.Resolver, keyMetadata, context.FileAad, rowGroup, column, context.Algorithm, mode.Key == 1);
    }

    /// <summary>Authenticates an encrypted page index when present.</summary>
    /// <param name="source">Caller-owned input.</param>
    /// <param name="chunk">Parsed column chunk.</param>
    /// <param name="crypto">Column crypto state.</param>
    /// <param name="fields">Offset and length identifiers and module kind.</param>
    /// <param name="footerStart">Exclusive end of the data region.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>A task that completes after authentication.</returns>
    private static async ValueTask AuthenticateIndexAsync(
        Stream source,
        Dictionary<int, object> chunk,
        ParquetEncryptedColumn crypto,
        (int Offset, int Length, ParquetModule Module) fields,
        long footerStart,
        CancellationToken token)
    {
        if (!chunk.ContainsKey(fields.Offset) && !chunk.ContainsKey(fields.Length))
        {
            return;
        }

        var bytes = await ReadEncryptedRegionAsync(source, ReadNumber(chunk, fields.Offset), ReadNumber(chunk, fields.Length), footerStart, token).ConfigureAwait(false);
        AuthenticateSingleModule(bytes, crypto, fields.Module);
    }

    /// <summary>Reads a complete length-prefixed encrypted module.</summary>
    /// <param name="source">Caller-owned input.</param>
    /// <param name="start">Module start offset.</param>
    /// <param name="footerStart">Exclusive end of the data region.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Encrypted module bytes.</returns>
    private static async ValueTask<byte[]> ReadFramedModuleAsync(Stream source, long start, long footerStart, CancellationToken token)
    {
        var prefix = await ReadEncryptedRegionAsync(source, start, sizeof(int), footerStart, token).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        return await ReadEncryptedRegionAsync(source, start, (long)length + sizeof(int), footerStart, token).ConfigureAwait(false);
    }

    /// <summary>Authenticates one complete metadata module and clears its plaintext.</summary>
    /// <param name="bytes">Length-prefixed module bytes.</param>
    /// <param name="crypto">Column crypto state.</param>
    /// <param name="module">The module kind.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AuthenticateSingleModule(byte[] bytes, ParquetEncryptedColumn crypto, ParquetModule module) =>
        CryptographicOperations.ZeroMemory(DecryptSingleModule(bytes, crypto.GetKey().Span, crypto.Aad(module)));

    /// <summary>Authenticates a module and requires it to occupy the remainder of the supplied frame.</summary>
    /// <param name="bytes">Frame bytes.</param>
    /// <param name="key">Host-provided key.</param>
    /// <param name="aad">The module identity.</param>
    /// <param name="offset">Start of the frame.</param>
    /// <returns>Plaintext module bytes.</returns>
    /// <exception cref="CryptographicException">The frame length or tag is invalid.</exception>
    private static byte[] DecryptSingleModule(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> key, ReadOnlySpan<byte> aad, int offset = 0)
    {
        var payload = ParquetCrypto.TakeFrame(bytes, ref offset);
        return offset == bytes.Length ? ParquetCrypto.Decrypt(payload, key, aad) : throw ParquetCrypto.AuthenticationError();
    }

    /// <summary>Holds host configuration and file identity for an authenticated file.</summary>
    /// <param name="Resolver">Host key callback.</param>
    /// <param name="FooterKeyMetadata">Footer key retrieval metadata.</param>
    /// <param name="FileAad">File identity for module AAD.</param>
    /// <param name="Algorithm">Authenticated file encryption algorithm.</param>
    /// <param name="ExpectedDigest">Externally trusted file digest when configured.</param>
    private sealed record ParquetEncryptionContext(
        ParquetKeyResolver Resolver,
        ReadOnlyMemory<byte> FooterKeyMetadata,
        byte[] FileAad,
        ParquetEncryptionAlgorithm Algorithm,
        byte[]? ExpectedDigest);
}

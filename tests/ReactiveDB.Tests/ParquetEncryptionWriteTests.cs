// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Writer credentials and encrypted module round trips.</summary>
public sealed class ParquetEncryptionWriteTests
{
    /// <summary>Repeated dictionary value.</summary>
    private const string RepeatedText = "repeated";

    /// <summary>Rows per group and final row index.</summary>
    private const int GroupRows = 2;

    /// <summary>Input row count.</summary>
    private const int RowCount = 3;

    /// <summary>Split-block filter size.</summary>
    private const int BloomBytes = 32;

    /// <summary>Footer credential fixture.</summary>
    private static readonly byte[] FooterKey = Convert.FromHexString("00112233445566778899AABBCCDDEEFF");

    /// <summary>Column credential fixture.</summary>
    private static readonly byte[] ColumnKey = Convert.FromHexString("FFEEDDCCBBAA99887766554433221100");

    /// <summary>File identity fixture.</summary>
    private static readonly byte[] Prefix = "writer-fixture"u8.ToArray();

    /// <summary>Exercises both footer modes, AAD storage choices, and supported algorithms.</summary>
    /// <param name="encryptFooter">Whether the footer is encrypted.</param>
    /// <param name="storePrefix">Whether the AAD prefix is in the file.</param>
    /// <param name="algorithm">Page-body algorithm.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, true, ParquetEncryptionAlgorithm.AesGcmV1)]
    [Arguments(true, false, ParquetEncryptionAlgorithm.AesGcmV1)]
    [Arguments(false, true, ParquetEncryptionAlgorithm.AesGcmV1)]
    [Arguments(false, false, ParquetEncryptionAlgorithm.AesGcmV1)]
    [Arguments(true, true, ParquetEncryptionAlgorithm.AesGcmCtrV1)]
    [Arguments(true, false, ParquetEncryptionAlgorithm.AesGcmCtrV1)]
    [Arguments(false, true, ParquetEncryptionAlgorithm.AesGcmCtrV1)]
    [Arguments(false, false, ParquetEncryptionAlgorithm.AesGcmCtrV1)]
    public async Task RoundTrip(bool encryptFooter, bool storePrefix, ParquetEncryptionAlgorithm algorithm)
    {
        await using var output = new MemoryStream();
        var options = Options(encryptFooter, storePrefix, algorithm);
        await Assert.That(await Parquet.WriteAsync(Rows(), Schema(), output, options, CancellationToken.None)).IsEqualTo(RowCount);
        var bytes = output.ToArray();
        var reader = new ParquetEncryptionReadOptions
        {
            KeyResolver = Resolve,
            AadPrefix = storePrefix ? (ReadOnlyMemory<byte>?)null : new ReadOnlyMemory<byte>(Prefix),
            ExpectedFileSha256 = algorithm == ParquetEncryptionAlgorithm.AesGcmCtrV1 ? new ReadOnlyMemory<byte>(SHA256.HashData(bytes)) : (ReadOnlyMemory<byte>?)null,
        };
        output.Position = 0;
        var count = 0;
        await foreach (var row in Parquet.ReadEncryptedAsync(output, reader, CancellationToken.None))
        {
            await Assert.That(row["id"]).IsEqualTo(count);
            await Assert.That(row["text"]).IsEqualTo(RepeatedText);
            count++;
        }

        await Assert.That(count).IsEqualTo(RowCount);
        await Assert.That(output.CanRead).IsTrue();
    }

    /// <summary>Authenticates row-group identities before returning the first row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SwappedGroupBodies()
    {
        await using var output = new MemoryStream();
        var options = new ParquetWriteOptions { RowGroupSize = 1, Encryption = new() { KeyResolver = static _ => FooterKey } };
        var schema = new Dictionary<string, Type> { ["id"] = typeof(int) };
        await Parquet.WriteAsync(Rows(), schema, output, options, CancellationToken.None);
        var bytes = output.ToArray();
        var firstBody = NextFrame(bytes, sizeof(int));
        var secondHeader = NextFrame(bytes, firstBody);
        var secondBody = NextFrame(bytes, secondHeader);
        var firstLength = secondHeader - firstBody;
        var secondLength = NextFrame(bytes, secondBody) - secondBody;
        await Assert.That(firstLength).IsEqualTo(secondLength);
        var saved = bytes.AsSpan(firstBody, firstLength).ToArray();
        bytes.AsSpan(secondBody, secondLength).CopyTo(bytes.AsSpan(firstBody, firstLength));
        saved.AsSpan().CopyTo(bytes.AsSpan(secondBody, secondLength));
        await using var input = new MemoryStream(bytes);
        var credentials = new ParquetEncryptionReadOptions { KeyResolver = static _ => FooterKey };
        await using var enumerator = Parquet.ReadEncryptedAsync(input, credentials, CancellationToken.None).GetAsyncEnumerator();
        await Assert.ThrowsAsync<CryptographicException>(async () => _ = await enumerator.MoveNextAsync());
    }

    /// <summary>Rejects a mismatching externally supplied file identity.</summary>
    /// <param name="storePrefix">Whether the identity is stored.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task WrongAad(bool storePrefix)
    {
        await using var output = new MemoryStream();
        await Parquet.WriteAsync(Rows(), Schema(), output, Options(true, storePrefix, ParquetEncryptionAlgorithm.AesGcmV1), CancellationToken.None);
        output.Position = 0;
        var reader = new ParquetEncryptionReadOptions { KeyResolver = Resolve, AadPrefix = "wrong"u8.ToArray() };
        await Assert.ThrowsAsync<CryptographicException>(async () =>
        {
            await foreach (var row in Parquet.ReadEncryptedAsync(output, reader, CancellationToken.None))
            {
                _ = row;
            }
        });
    }

    /// <summary>Sanitizes failed credential callbacks before emitting file bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResolverFailure()
    {
        await using var output = new MemoryStream();
        var options = new ParquetWriteOptions { Encryption = new ParquetEncryptionWriteOptions { KeyResolver = static _ => throw new InvalidOperationException("private-provider-detail") } };
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Parquet.WriteAsync(Rows(), Schema(), output, options, CancellationToken.None).AsTask());
        await Assert.That(exception?.Message).IsEqualTo("ParquetKeyRequired: a host-provided key is required.");
        await Assert.That(output.Length).IsEqualTo(0);
    }

    /// <summary>Preserves credential-provider cancellation before emitting bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResolverCancellation()
    {
        await using var output = new MemoryStream();
        var options = new ParquetWriteOptions { Encryption = new ParquetEncryptionWriteOptions { KeyResolver = static _ => throw new OperationCanceledException() } };
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Parquet.WriteAsync(Rows(), Schema(), output, options, CancellationToken.None).AsTask());
        await Assert.That(output.Length).IsEqualTo(0);
    }

    /// <summary>Creates the module combinations exercised by every round trip.</summary>
    /// <param name="encryptFooter">Footer mode.</param>
    /// <param name="storePrefix">AAD representation.</param>
    /// <param name="algorithm">Page-body algorithm.</param>
    /// <returns>Writer options.</returns>
    private static ParquetWriteOptions Options(bool encryptFooter, bool storePrefix, ParquetEncryptionAlgorithm algorithm) => new()
    {
        DictionaryEncoding = true,
        WritePageChecksums = true,
        BloomFilterBytes = BloomBytes,
        RowGroupSize = GroupRows,
        Encryption = new ParquetEncryptionWriteOptions
        {
            KeyResolver = Resolve,
            FooterKeyMetadata = "footer"u8.ToArray(),
            ColumnKeyMetadata = static path => path[0] == "text" ? new ReadOnlyMemory<byte>("column"u8.ToArray()) : (ReadOnlyMemory<byte>?)null,
            EncryptFooter = encryptFooter,
            Algorithm = algorithm,
            AadPrefix = Prefix,
            StoreAadPrefix = storePrefix,
        },
    };

    /// <summary>Resolves both independently identified credential fixtures.</summary>
    /// <param name="metadata">Opaque credential identifier.</param>
    /// <returns>The matching fixture credential, or null.</returns>
    private static ReadOnlyMemory<byte>? Resolve(ReadOnlyMemory<byte> metadata)
    {
        if (metadata.Span.SequenceEqual("footer"u8))
        {
            return FooterKey;
        }

        return metadata.Span.SequenceEqual("column"u8) ? new ReadOnlyMemory<byte>(ColumnKey) : (ReadOnlyMemory<byte>?)null;
    }

    /// <summary>Advances over a length-prefixed encrypted module.</summary>
    /// <param name="bytes">Serialized encrypted file.</param>
    /// <param name="offset">Module length prefix offset.</param>
    /// <returns>Offset immediately after the module.</returns>
    private static int NextFrame(byte[] bytes, int offset) =>
        checked(offset + sizeof(int) + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset)));

    /// <summary>Creates the declared schema.</summary>
    /// <returns>Ordered scalar columns.</returns>
    private static Dictionary<string, Type> Schema() => new() { ["id"] = typeof(int), ["text"] = typeof(string) };

    /// <summary>Provides repeated strings across multiple row groups.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["id"] = 0, ["text"] = RepeatedText };
        yield return new Dictionary<string, object?> { ["id"] = 1, ["text"] = RepeatedText };
        yield return new Dictionary<string, object?> { ["id"] = GroupRows, ["text"] = RepeatedText };
    }
}

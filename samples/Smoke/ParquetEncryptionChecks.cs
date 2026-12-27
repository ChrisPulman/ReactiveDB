// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises modular Parquet encryption in the packaged native consumer.</summary>
internal static class ParquetEncryptionChecks
{
    /// <summary>Verifies both algorithms and footer modes and rejects an incorrect decryption key.</summary>
    /// <returns>Smoke verification completion.</returns>
    internal static async Task VerifyAsync()
    {
        await VerifyFooterAsync(true, ParquetEncryptionAlgorithm.AesGcmV1).ConfigureAwait(false);
        await VerifyFooterAsync(false, ParquetEncryptionAlgorithm.AesGcmV1).ConfigureAwait(false);
        await VerifyFooterAsync(true, ParquetEncryptionAlgorithm.AesGcmCtrV1).ConfigureAwait(false);
        await VerifyFooterAsync(false, ParquetEncryptionAlgorithm.AesGcmCtrV1).ConfigureAwait(false);
    }

    /// <summary>Writes and authenticates a single encrypted row.</summary>
    /// <param name="encryptFooter">Whether to encrypt or sign the footer.</param>
    /// <param name="algorithm">Page encryption algorithm.</param>
    /// <returns>Smoke verification completion.</returns>
    /// <exception cref="InvalidOperationException">The encrypted round trip or rejection failed.</exception>
    private static async Task VerifyFooterAsync(bool encryptFooter, ParquetEncryptionAlgorithm algorithm)
    {
        const int keyLength = 16;
        const int expected = 42;
        const string column = "value";
        var key = new byte[keyLength];
        var wrongKey = new byte[keyLength];
        wrongKey[0] = 1;
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [column] = expected }];
        ParquetField[] schema = [ParquetField.Scalar(column, typeof(int))];
        var options = new ParquetWriteOptions { Encryption = new() { Algorithm = algorithm, EncryptFooter = encryptFooter, KeyResolver = _ => key } };
        await using var stream = new MemoryStream();
        var written = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), schema, stream, options, CancellationToken.None).ConfigureAwait(false);
        var digest = algorithm == ParquetEncryptionAlgorithm.AesGcmCtrV1
            ? SHA256.HashData(stream.ToArray())
            : (ReadOnlyMemory<byte>?)null;
        stream.Position = 0;
        var read = new ParquetEncryptionReadOptions { KeyResolver = _ => key, ExpectedFileSha256 = digest };
        var actual = await Parquet.ReadEncryptedAsync(stream, read, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (written != 1 || actual is not [var row] || row[column] is not int value || value != expected)
        {
            throw new InvalidOperationException("Encrypted Parquet round trip failed.");
        }

        stream.Position = 0;
        try
        {
            var wrong = new ParquetEncryptionReadOptions { KeyResolver = _ => wrongKey, ExpectedFileSha256 = digest };
            _ = await Parquet.ReadEncryptedAsync(stream, wrong, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        }
        catch (CryptographicException)
        {
            return;
        }

        throw new InvalidOperationException("Encrypted Parquet accepted an incorrect key.");
    }
}

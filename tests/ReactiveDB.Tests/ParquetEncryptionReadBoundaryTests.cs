// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Checks host trust and diagnostic boundaries before encrypted rows are returned.</summary>
public sealed class ParquetEncryptionReadBoundaryTests
{
    /// <summary>Single declared integer column.</summary>
    private const string Identifier = "id";

    /// <summary>Fixture credential text also used to probe diagnostic redaction.</summary>
    private const string CredentialText = "boundary-testkey";

    /// <summary>Public credential used only by these round trips.</summary>
    private static readonly byte[] Key = "boundary-testkey"u8.ToArray();

    /// <summary>Accepts an optional trusted digest for authenticated page files.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task GcmAcceptsMatchingTrustedDigest()
    {
        await using var input = await CreateAsync(true);
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key, AadPrefix = ReadOnlyMemory<byte>.Empty, ExpectedFileSha256 = SHA256.HashData(input.ToArray()) };
        var limits = new ParquetReadLimits(input.Length, 1, 1, input.Length);
        var rows = await Parquet.ReadEncryptedAsync(input, limits, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Identifier]).IsEqualTo(1);
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Rejects a wrong digest or a malformed digest before a first row.</summary>
    /// <param name="length">Number of supplied digest bytes.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(SHA256.HashSizeInBytes)]
    public async Task GcmRejectsUntrustedDigestBeforeFirstRow(int length)
    {
        await using var input = await CreateAsync(true);
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key, ExpectedFileSha256 = new byte[length] };
        await using var rows = Parquet.ReadEncryptedAsync(input, options, CancellationToken.None).GetAsyncEnumerator();
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<CryptographicException>();
        await Assert.That(error!.Message).IsEqualTo("ParquetAuthenticationFailed: file authentication failed.");
        await Assert.That(error.InnerException).IsNull();
    }

    /// <summary>Accepts ordinary plaintext input through the ordinary reader.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task OrdinaryReaderAcceptsPlaintext()
    {
        await using var input = await CreateAsync(false);
        var rows = await Parquet.ReadAsync(input, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
    }

    /// <summary>Requiring credentials also requires encryption on the supplied file.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EncryptedReaderRejectsPlaintextBeforeFirstRow()
    {
        await using var input = await CreateAsync(false);
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key };
        await using var rows = Parquet.ReadEncryptedAsync(input, options, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<CryptographicException>();
    }

    /// <summary>Does not propagate credential-provider details through read diagnostics.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadResolverFailureHasNoProviderDetails()
    {
        await using var input = await CreateAsync(true);
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => throw new InvalidOperationException(CredentialText) };
        await using var rows = Parquet.ReadEncryptedAsync(input, options, CancellationToken.None).GetAsyncEnumerator();
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).IsEqualTo("ParquetKeyRequired: a host-provided key is required.");
        await Assert.That(error.InnerException).IsNull();
        await Assert.That(error.ToString().Contains(CredentialText, StringComparison.Ordinal)).IsFalse();
    }

    /// <summary>Preserves cancellation identity without retaining a provider's exception text.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReadResolverCancellationHasNoProviderDetails()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await using var input = await CreateAsync(true);
        var options = new ParquetEncryptionReadOptions { KeyResolver = _ => throw new OperationCanceledException(CredentialText, cancellation.Token) };
        await using var rows = Parquet.ReadEncryptedAsync(input, options, CancellationToken.None).GetAsyncEnumerator();
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(error!.CancellationToken).IsEqualTo(cancellation.Token);
        await Assert.That(error.InnerException).IsNull();
        await Assert.That(error.ToString().Contains(CredentialText, StringComparison.Ordinal)).IsFalse();
    }

    /// <summary>Rejects missing host capabilities and limits at the public reader boundary.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsMissingReadArguments()
    {
        await using var input = await CreateAsync(true);
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key };
        var limits = new ParquetReadLimits(input.Length, 1, 1, input.Length);
        await Assert.That(() => Parquet.ReadEncryptedAsync(input, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => Parquet.ReadEncryptedAsync(input, null!, options, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => Parquet.ReadEncryptedAsync(input, limits, null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Completes an authenticated empty input without producing a row.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AcceptsEmptyEncryptedInput()
    {
        await using var input = await CreateAsync(true, true);
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key };
        var rows = await Parquet.ReadEncryptedAsync(input, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Allows a consumer to stop after its first authenticated row.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisposesEncryptedInputAfterFirstRow()
    {
        await using var input = await CreateAsync(true);
        var options = new ParquetEncryptionReadOptions { KeyResolver = static _ => Key };
        await using var rows = Parquet.ReadEncryptedAsync(input, options, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await rows.MoveNextAsync()).IsTrue();
        await Assert.That(rows.Current[Identifier]).IsEqualTo(1);
    }

    /// <summary>Creates a file with a single declared integer column.</summary>
    /// <param name="encrypted">Whether host credentials protect the file.</param>
    /// <param name="empty">Whether the input has no rows.</param>
    /// <returns>The caller-owned file positioned at its beginning.</returns>
    private static async Task<MemoryStream> CreateAsync(bool encrypted, bool empty = false)
    {
        var output = new MemoryStream();
        var options = new ParquetWriteOptions { Encryption = encrypted ? new ParquetEncryptionWriteOptions { KeyResolver = static _ => Key } : null };
        await Parquet.WriteAsync(Rows(empty), new Dictionary<string, Type> { [Identifier] = typeof(int) }, output, options, CancellationToken.None);
        output.Position = 0;
        return output;
    }

    /// <summary>Provides the one-row test input.</summary>
    /// <param name="empty">Whether to omit the input row.</param>
    /// <returns>A declared integer row.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(bool empty)
    {
        await Task.CompletedTask;
        if (empty)
        {
            yield break;
        }

        yield return new Dictionary<string, object?> { [Identifier] = 1 };
    }
}

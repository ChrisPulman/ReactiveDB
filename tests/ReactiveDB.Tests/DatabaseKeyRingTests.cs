// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies the host key ring, provider failures and key errors.</summary>
public sealed class DatabaseKeyRingTests
{
    /// <summary>Identifier length above the supported limit.</summary>
    private const int LongIdentifier = 257;

    /// <summary>Rotates, removes and erases host keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RingRotatesRemovesAndErases()
    {
        var ring = EncryptedFixture.Ring();
        var first = EncryptedFixture.Key(EncryptedFixture.FirstSeed);
        var second = EncryptedFixture.Key(EncryptedFixture.SecondSeed);
        var copy = new byte[DatabaseKeyRing.KeySize];
        await Assert.That(ring.CurrentKeyId).IsEqualTo(EncryptedFixture.FirstKey);
        await Assert.That(await ring.CopyKeyAsync(EncryptedFixture.FirstKey, copy, CancellationToken.None)).IsTrue();
        await Assert.That(copy.AsSpan().SequenceEqual(first)).IsTrue();
        await Assert.That(await ring.CopyKeyAsync(EncryptedFixture.SecondKey, copy, CancellationToken.None)).IsFalse();
        await Assert.That(await ring.CopyKeyAsync(EncryptedFixture.FirstKey, new byte[1], CancellationToken.None)).IsFalse();
        await Assert.That(() => ring.Remove(EncryptedFixture.FirstKey)).Throws<ArgumentException>();
        await Assert.That(() => ring.Rotate(EncryptedFixture.FirstKey, second)).Throws<ArgumentException>();
        ring.Rotate(EncryptedFixture.SecondKey, second);
        await Assert.That(ring.CurrentKeyId).IsEqualTo(EncryptedFixture.SecondKey);
        await Assert.That(ring.Remove(EncryptedFixture.FirstKey)).IsTrue();
        await Assert.That(ring.Remove(EncryptedFixture.FirstKey)).IsFalse();
        ring.Dispose();
        ring.Dispose();
        await Assert.That(async () => await ring.CopyKeyAsync(EncryptedFixture.SecondKey, copy, CancellationToken.None)).Throws<ObjectDisposedException>();
        await Assert.That(() => ring.Rotate(EncryptedFixture.FirstKey, first)).Throws<ObjectDisposedException>();
    }

    /// <summary>Rejects key identifiers and lengths outside the envelope format.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RingValidatesArguments()
    {
        var key = EncryptedFixture.Key(EncryptedFixture.FirstSeed);
        await Assert.That(() => new DatabaseKeyRing(" ", key)).Throws<ArgumentException>();
        await Assert.That(() => new DatabaseKeyRing(new('k', LongIdentifier), key)).Throws<ArgumentException>();
        await Assert.That(() => new DatabaseKeyRing("\ud800", key)).Throws<ArgumentException>();
        await Assert.That(() => new DatabaseKeyRing(EncryptedFixture.FirstKey, key.AsSpan(1))).Throws<ArgumentException>();
        using var ring = EncryptedFixture.Ring();
        await Assert.That(() => ring.Remove(null!)).Throws<ArgumentNullException>();
        await Assert.That(async () => await ring.CopyKeyAsync(null!, default, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Hides provider exceptions, which could contain key details, and forwards cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProviderFailuresAreHidden()
    {
        using var fixture = new EncryptedFixture();
        var failing = new FailingProvider(null);
        var error = await Assert.That(async () => await EncryptedFixture.OpenAsync(fixture.Database, failing)).Throws<DatabaseKeyException>();
        await Assert.That(error!.ToString()).DoesNotContain(EncryptedFixture.Marker);
        using var cancellation = new CancellationTokenSource();
        var cancelling = new FailingProvider(cancellation);
        await Assert.That(async () => await DatabaseFile.OpenAsync(fixture.Database, new(), new DatabaseFileOptions { KeyProvider = cancelling }, cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(File.Exists(fixture.Database)).IsFalse();
    }

    /// <summary>Provides the standard exception constructors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeyExceptionHasStandardConstructors()
    {
        var inner = new InvalidOperationException();
        await Assert.That(new DatabaseKeyException().Message).Contains("key");
        await Assert.That(new DatabaseKeyException(EncryptedFixture.FirstKey).Message).IsEqualTo(EncryptedFixture.FirstKey);
        await Assert.That(new DatabaseKeyException(EncryptedFixture.FirstKey, inner).InnerException).IsSameReferenceAs(inner);
    }

    /// <summary>Host key source that fails, optionally after cancelling the caller.</summary>
    /// <param name="cancellation">Token source to cancel, or null.</param>
    private sealed class FailingProvider(CancellationTokenSource? cancellation) : IDatabaseKeyProvider
    {
        /// <inheritdoc/>
        public string CurrentKeyId => EncryptedFixture.FirstKey;

        /// <inheritdoc/>
        public async ValueTask<bool> CopyKeyAsync(string keyId, Memory<byte> destination, CancellationToken cancellationToken)
        {
            await (cancellation?.CancelAsync() ?? Task.CompletedTask);
            throw new NotSupportedException(EncryptedFixture.Marker);
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Security.Cryptography;

namespace ReactiveDB.Tests;

/// <summary>Verifies cooperative recovery preserves legacy digests and discovery order.</summary>
public sealed class JournalRecoveryWorkTests
{
    /// <summary>Cancellation raised while consuming a hash batch stops before completion.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationDuringHashBatchIsObserved()
    {
        using var cancellation = new CancellationTokenSource();
        using var owner = new CancellingMemory(cancellation);
        await Assert.That(async () => await JournalRecoveryWork.HashAsync(owner.Memory, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Cancellation raised during DOM parsing is observed before returning ownership.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationDuringParsingIsObserved()
    {
        using var cancellation = new CancellationTokenSource();
        using var owner = new CancellingMemory(cancellation);
        await Assert.That(async () => await JournalRecoveryWork.ParseAsync(owner.Memory, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(static async () => await JournalRecoveryWork.ParseAsync("invalid"u8.ToArray(), CancellationToken.None)).Throws<InvalidDataException>();
        using var parsed = await JournalRecoveryWork.ParseAsync("1"u8.ToArray(), CancellationToken.None);
        await Assert.That(parsed.RootElement.GetInt32()).IsEqualTo(1);
    }

    /// <summary>Payloads larger than one hash batch yield before parsing and still produce the same document.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LargePayloadYieldsThenParses()
    {
        const int length = 65_537;
        const int quotes = 2;
        var payload = new byte[length + quotes];
        Array.Fill(payload, (byte)'a');
        payload[0] = (byte)'"';
        payload[^1] = (byte)'"';
        using var document = await JournalRecoveryWork.ParseAsync(payload, CancellationToken.None);
        await Assert.That(document.RootElement.GetString()!.Length).IsEqualTo(length);
    }

    /// <summary>Cancellation raised while hashing a staged payload prevents creating the staging file.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancellationDuringStagingHashSkipsFile()
    {
        var directory = Directory.CreateTempSubdirectory();
        var temporary = Path.Combine(directory.FullName, "staged.tmp");
        try
        {
            using var cancellation = new CancellationTokenSource();
            using var owner = new CancellingMemory(cancellation);
            await Assert.That(async () => await DatabaseFile.WriteFileAsync(temporary, owner.Memory, cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(File.Exists(temporary)).IsFalse();
            await DatabaseFile.WriteFileAsync(temporary, "1"u8.ToArray(), CancellationToken.None);
            var bytes = await File.ReadAllBytesAsync(temporary);
            await Assert.That(CryptographicOperations.FixedTimeEquals(bytes.AsSpan(0, SHA256.HashSizeInBytes), SHA256.HashData("1"u8))).IsTrue();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks empty, partial and multiple hash batches.</summary>
    /// <param name="length">Payload size.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(131_073)]
    public async Task LegacyHashIsUnchanged(int length)
    {
        var payload = new byte[length];
        Array.Fill(payload, byte.MaxValue);
        var actual = await JournalRecoveryWork.HashAsync(payload, CancellationToken.None);
        await Assert.That(CryptographicOperations.FixedTimeEquals(actual, SHA256.HashData(payload))).IsTrue();
    }

    /// <summary>Cancellation prevents discovery and hashing before work starts.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancelledRecoveryStopsBeforeWork()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await JournalRecoveryWork.DiscoverAsync("unused", cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(async () => await JournalRecoveryWork.HashAsync(new byte[1], cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(static async () => await JournalRecoveryWork.DiscoverAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Multiple discovery batches retain numeric ordering and ignore staging files.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DiscoveryOrdersAllBatches()
    {
        const int count = 257;
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "checkpoint");
        try
        {
            await Assert.That((await JournalRecoveryWork.DiscoverAsync(path, CancellationToken.None)).Count).IsEqualTo(0);
            _ = Directory.CreateDirectory($"{path}.wal");
            for (var version = count; version > 0; version--)
            {
                await File.WriteAllTextAsync(Path.Combine($"{path}.wal", $"{version:D20}.wal"), string.Empty);
            }

            await File.WriteAllTextAsync(Path.Combine($"{path}.wal", "staged.tmp"), string.Empty);
            var files = await JournalRecoveryWork.DiscoverAsync(path, CancellationToken.None);
            await Assert.That(files.Count).IsEqualTo(count);
            long expected = 1;
            foreach (var version in files.Keys)
            {
                await Assert.That(version).IsEqualTo(expected);
                expected++;
            }

            await File.WriteAllTextAsync(Path.Combine($"{path}.wal", "bad.wal"), string.Empty);
            await Assert.That(async () => await JournalRecoveryWork.DiscoverAsync(path, CancellationToken.None)).Throws<InvalidDataException>();
            File.Delete(Path.Combine($"{path}.wal", "bad.wal"));
            await File.WriteAllTextAsync(Path.Combine($"{path}.wal", "99999999999999999999.wal"), string.Empty);
            await Assert.That(async () => await JournalRecoveryWork.DiscoverAsync(path, CancellationToken.None)).Throws<InvalidDataException>();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Cancels when the verifier first consumes the payload span.</summary>
    /// <param name="cancellation">Cancellation trigger.</param>
    private sealed class CancellingMemory(CancellationTokenSource cancellation) : MemoryManager<byte>
    {
        /// <summary>One verification batch.</summary>
        private readonly byte[] _bytes = "1"u8.ToArray();

        /// <inheritdoc/>
        public override Memory<byte> Memory => CreateMemory(_bytes.Length);

        /// <inheritdoc/>
        public override Span<byte> GetSpan()
        {
            cancellation.Cancel();
            return _bytes;
        }

        /// <inheritdoc/>
        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Unpin() => throw new NotSupportedException();

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
        }
    }
}

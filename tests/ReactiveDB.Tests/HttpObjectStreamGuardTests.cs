// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks async-only HTTP object cursor guards and disposed state.</summary>
public sealed class HttpObjectStreamGuardTests
{
    /// <summary>Maximum trusted object size.</summary>
    private const long Maximum = 100;

    /// <summary>Rejects synchronous data operations and mutation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task UnsupportedOperationsAreRejected()
    {
        using var client = HttpFixture.Client(static _ => HttpFixture.Full([]));
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, Maximum);
        await using var stream = source.OpenRead();
        byte[] bytes = [0];
        await Assert.That(() => stream.Read(bytes, 0, 1)).Throws<NotSupportedException>();
        await Assert.That(() => stream.ReadByte()).Throws<NotSupportedException>();
        await Assert.That(() => stream.Write(bytes, 0, 1)).Throws<NotSupportedException>();
        await Assert.That(() => stream.WriteByte(0)).Throws<NotSupportedException>();
        await Assert.That(() => stream.SetLength(0)).Throws<NotSupportedException>();
        await Assert.That(stream.CanWrite).IsFalse();
        await Assert.That(stream.CanSeek).IsTrue();
    }

    /// <summary>Validates seeking and asynchronous buffer arguments without issuing requests.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InvalidSeeksAndBuffersAreRejected()
    {
        using var client = HttpFixture.Client(static _ => HttpFixture.Full([]));
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, Maximum);
        await using var stream = source.OpenRead();
        const int invalidOrigin = 99;
        await Assert.That(() => stream.Seek(-1, SeekOrigin.Begin)).Throws<IOException>();
        await Assert.That(() => stream.Seek(0, (SeekOrigin)invalidOrigin)).Throws<ArgumentException>();
        await Assert.That(() => stream.Position = -1).Throws<ArgumentOutOfRangeException>();
        Func<byte[], int, int, CancellationToken, Task<int>> arrayRead = stream.ReadAsync;
        await Assert.That(async () => await arrayRead(null!, 0, 1, CancellationToken.None)).Throws<ArgumentNullException>();
        byte[] bytes = [0];
        await Assert.That(async () => await arrayRead(bytes, -1, 1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        const int excessive = 2;
        await Assert.That(async () => await arrayRead(bytes, 0, excessive, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        stream.Position = long.MaxValue;
        await Assert.That(() => stream.Seek(1, SeekOrigin.Current)).Throws<IOException>();
        await Assert.That(await stream.ReadAsync(bytes.AsMemory(), CancellationToken.None)).IsEqualTo(0);
    }

    /// <summary>Rejects cursor operations after disposal while leaving another cursor usable.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisposedCursorDoesNotInvalidateSibling()
    {
        using var client = HttpFixture.Client(static _ => HttpFixture.Full([]));
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, Maximum);
        var disposed = source.OpenRead();
        await disposed.DisposeAsync();
        await using var sibling = source.OpenRead();
        await Assert.That(() => disposed.Length).Throws<ObjectDisposedException>();
        await Assert.That(() => disposed.Position).Throws<ObjectDisposedException>();
        await Assert.That(() => disposed.Seek(0, SeekOrigin.Begin)).Throws<ObjectDisposedException>();
        await Assert.That(() => disposed.Flush()).Throws<ObjectDisposedException>();
        await Assert.That(async () => await disposed.ReadAsync(Memory<byte>.Empty, CancellationToken.None)).Throws<ObjectDisposedException>();
        await Assert.That(sibling.Length).IsEqualTo(0L);
        await Assert.That(await sibling.ReadAsync(Memory<byte>.Empty, CancellationToken.None)).IsEqualTo(0);
    }
}

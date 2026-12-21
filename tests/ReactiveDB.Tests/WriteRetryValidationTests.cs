// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks argument and lifetime validation for retrying writes.</summary>
public sealed class WriteRetryValidationTests
{
    /// <summary>Rejects a missing callback or options on an in-memory database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabaseRejectsNullArguments()
    {
        var database = new Database();
        var options = Options();
        await Assert.That(async () => await database.WriteWithRetryAsync(null!, options, CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(async () => await database.WriteWithRetryAsync(static (_, _, _) => ValueTask.CompletedTask, null!, CancellationToken.None))
            .Throws<ArgumentNullException>();
    }

    /// <summary>Rejects a missing callback or options on an open file-backed database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FileRejectsNullArguments() => WithPathAsync(static async path =>
    {
        await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        var options = Options();
        await Assert.That(async () => await database.WriteWithRetryAsync(null!, options, CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(async () => await database.WriteWithRetryAsync(static (_, _, _) => ValueTask.CompletedTask, null!, CancellationToken.None))
            .Throws<ArgumentNullException>();
    });

    /// <summary>A disposed file rejects the operation without invoking its callback.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DisposedFileRejectsWrite() => WithPathAsync(static async path =>
    {
        var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await database.DisposeAsync();
        var called = false;
        await Assert.That(async () => await database.WriteWithRetryAsync(
            (_, _, _) =>
            {
                called = true;
                return ValueTask.CompletedTask;
            },
            Options(),
            CancellationToken.None)).Throws<ObjectDisposedException>();
        await Assert.That(called).IsFalse();
    });

    /// <summary>Creates valid finite retry options.</summary>
    /// <returns>Retry options.</returns>
    private static DatabaseWriteRetryOptions Options() => new(1, TimeSpan.Zero, TimeSpan.FromSeconds(1));
}

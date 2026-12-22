// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies inspection rejects inconsistent checkpoint observations.</summary>
public sealed class SqlStorageIntegrityTests
{
    /// <summary>Checks short headers, truncated pages and inconsistent page contents.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task InvalidFraming() => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await CheckpointPages.WriteAsync(path, "payload"u8.ToArray(), token);
        var page = await File.ReadAllBytesAsync(path, token);
        page[CheckpointPages.LengthOffset] = 0;
        _ = SHA256.HashData(page.AsSpan(0, CheckpointPages.SignedSize), page.AsSpan(CheckpointPages.SignedSize));
        await File.WriteAllBytesAsync(path, page, token);
        await Assert.That(async () => await SqlStorageFiles.MeasureAsync(path, token)).Throws<InvalidDataException>();
        await File.WriteAllBytesAsync(path, page[..^1], token);
        await Assert.That(async () => await SqlStorageFiles.MeasureAsync(path, token)).Throws<InvalidDataException>();
        await File.WriteAllBytesAsync(path, [], token);
        await Assert.That(async () => await SqlStorageFiles.MeasureAsync(path, token)).Throws<InvalidDataException>();
    });

    /// <summary>A changed timestamp, length or journal set invalidates the observation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task InconsistentCapture() => WithPathAsync(async path =>
    {
        await File.WriteAllTextAsync(path, "data", CancellationToken.None);
        var file = new FileInfo(path);
        var stamp = file.LastWriteTimeUtc;
        await Assert.That(() => SqlStorageFiles.ValidateCapture(file, stamp, file.Length, false)).Throws<IOException>();
        await Assert.That(() => SqlStorageFiles.ValidateCapture(file, stamp.AddSeconds(-1), file.Length, true)).Throws<IOException>();
        await Assert.That(() => SqlStorageFiles.ValidateCapture(file, stamp, 0, true)).Throws<IOException>();
    });
}

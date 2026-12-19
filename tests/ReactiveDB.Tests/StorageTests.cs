// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks JSON snapshot behavior.</summary>
public sealed class StorageTests
{
    /// <summary>Verifies file state after a storage operation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SnapshotRoundTripsAndReplacesExistingFile()
    {
        const int second = 2;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await File.WriteAllTextAsync(path, "old");
            var table = new Table<int, int>(static row => row);
            _ = await table.InsertAsync([1, second]);
            await TableStorage.SaveAsync(table, path, StorageJsonContext.Default.Int32Array, CancellationToken.None);
            var restored = await TableStorage.LoadAsync(path, static row => row, StorageJsonContext.Default.Int32Array, CancellationToken.None);
            var rows = new List<int>();
            await foreach (var row in restored.ReadAsync())
            {
                rows.Add(row);
            }

            await Assert.That(rows.Count).IsEqualTo(second);
            await Assert.That(rows.Contains(1)).IsTrue();
            await Assert.That(rows.Contains(second)).IsTrue();
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Verifies file state after a storage operation.</summary>
    /// <param name="snapshot">Malformed snapshot text.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("null")]
    [Arguments("[1,2,2]")]
    public async Task InvalidSnapshotIsRejected(string snapshot)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await File.WriteAllTextAsync(path, snapshot);
            await Assert.That(async () => await TableStorage.LoadAsync(path, static row => row, StorageJsonContext.Default.Int32Array, CancellationToken.None)).Throws<JsonException>();
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Verifies file state after a storage operation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CancellationPreservesExistingSnapshot()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await File.WriteAllTextAsync(path, "original");
            var table = new Table<int, int>(static row => row);
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            await Assert.That(async () => await TableStorage.SaveAsync(table, path, StorageJsonContext.Default.Int32Array, cancellation.Token)).Throws<OperationCanceledException>();
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("original");
        }
        finally
        {
            File.Delete(path);
        }
    }
}

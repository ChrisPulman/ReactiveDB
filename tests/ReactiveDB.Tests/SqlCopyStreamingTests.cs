// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Streaming COPY readers observe cancellation and release their source handles.</summary>
public sealed class SqlCopyStreamingTests
{
    /// <summary>Cancellation after the first row is observed before another row is returned.</summary>
    /// <param name="json">Whether to read JSON instead of CSV.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationBetweenRowsReleasesFile(bool json)
    {
        using var root = new TransferRoot();
        var path = root.Combine(json ? "input.json" : "input.csv");
        await File.WriteAllTextAsync(path, json ? "{\"id\":1}\n{\"id\":2}\n" : "id\n1\n2\n");
        using var cancellation = new CancellationTokenSource();
        var options = SqlTransferOptions.For(json ? SqlTransferFormat.Json : SqlTransferFormat.Csv);
        await using (var reader = SqlTransferFiles.ReadAsync(path, ["id"], options, cancellation.Token).GetAsyncEnumerator())
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            cancellation.Cancel();
            _ = await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanWrite).IsTrue();
    }

    /// <summary>Stopping enumeration early disposes the open source file.</summary>
    /// <param name="json">Whether to read JSON instead of CSV.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EarlyDisposalReleasesFile(bool json)
    {
        using var root = new TransferRoot();
        var path = root.Combine(json ? "input.json" : "input.csv");
        await File.WriteAllTextAsync(path, json ? "{\"id\":1}\n{\"id\":2}\n" : "id\n1\n2\n");
        var options = SqlTransferOptions.For(json ? SqlTransferFormat.Json : SqlTransferFormat.Csv);
        await using (var reader = SqlTransferFiles.ReadAsync(path, ["id"], options, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
        }

        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanWrite).IsTrue();
    }
}

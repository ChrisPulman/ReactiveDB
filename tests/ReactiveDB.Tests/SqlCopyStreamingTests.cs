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
        using var statement = new CancellationTokenSource();
        using var cancellation = new CancellationTokenSource();
        var options = SqlTransferOptions.For(json ? SqlTransferFormat.Json : SqlTransferFormat.Csv);
        await using (var reader = SqlTransferFiles.ReadAsync(SqlFileAccess.Grant(root.Path)!, [path], ["id"], [], options, statement.Token)
            .GetAsyncEnumerator(cancellation.Token))
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            await cancellation.CancelAsync();
            _ = await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanWrite).IsTrue();
    }

    /// <summary>A full scan using independent statement and reader tokens releases every file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LinkedTokensCompleteBothInputs()
    {
        using var root = new TransferRoot();
        using var statement = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var first = root.Combine("first.csv");
        var second = root.Combine("second.csv");
        await File.WriteAllTextAsync(first, "id\n11\n");
        await File.WriteAllTextAsync(second, "id\n12\n");
        var options = SqlTransferOptions.ParseInputs("HEADER true", [first, second]);
        var source = SqlTransferFiles.ReadAsync(SqlFileAccess.Grant(root.Path)!, [first, second], ["id"], [], options, statement.Token);
        var rows = await source.ToArrayAsync(enumeration.Token);
        await Assert.That(rows[0]["id"]).IsEqualTo("11");
        await Assert.That(rows[1]["id"]).IsEqualTo("12");
        await using var exclusive = new FileStream(second, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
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
        await using (var reader = SqlTransferFiles.ReadAsync(SqlFileAccess.Grant(root.Path)!, [path], ["id"], [], options, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
        }

        await using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanWrite).IsTrue();
    }
}

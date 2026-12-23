// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks linked scan cancellation and exceptional cleanup of real input streams.</summary>
public sealed class FileScanLifetimeTests
{
    /// <summary>Relative scan input path.</summary>
    private const string Input = "lifetime.csv";

    /// <summary>Valid two-record input.</summary>
    private const string ValidInput = "id\n1\n2\n";

    /// <summary>Explicit schema prevents sampling from consuming a later conversion failure.</summary>
    private const string CsvArguments = "'lifetime.csv', header=true, columns={'id':'INTEGER'}";

    /// <summary>Distinct bind and enumeration tokens are linked before a late conversion failure.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LinkedTokensConversionFailureReleasesFile()
    {
        using var root = new TransferRoot();
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var path = root.Combine(Input);
        await File.WriteAllTextAsync(path, ValidInput);
        var data = await BindAsync(root, statement.Token);
        await File.WriteAllTextAsync(path, "id\n1\nnot_an_integer\n");
        await using (var rows = data.Rows.GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            await Assert.That(async () => await rows.MoveNextAsync()).Throws<FormatException>();
        }

        await AssertExclusiveAsync(path);
    }

    /// <summary>Either linked token cancels a subsequent read and releases the input.</summary>
    /// <param name="cancelStatement">Whether to cancel the binding token rather than the consumer token.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationAfterFirstRowReleasesFile(bool cancelStatement)
    {
        using var root = new TransferRoot();
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var path = root.Combine(Input);
        await File.WriteAllTextAsync(path, ValidInput);
        var data = await BindAsync(root, statement.Token);
        await using (var rows = data.Rows.GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            await (cancelStatement ? statement : consumer).CancelAsync();
            await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await AssertExclusiveAsync(path);
    }

    /// <summary>Partial disposal releases a live reader and allows independent replay.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LinkedTokensPartialReadCanReplay()
    {
        using var root = new TransferRoot();
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var path = root.Combine(Input);
        await File.WriteAllTextAsync(path, ValidInput);
        var data = await BindAsync(root, statement.Token);
        await using (var rows = data.Rows.GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
        }

        await AssertExclusiveAsync(path);
        var replayed = await data.Rows.ToArrayAsync(consumer.Token);
        const int expectedRows = 2;
        await Assert.That(replayed.Length).IsEqualTo(expectedRows);
        await Assert.That(replayed[0][0]).IsEqualTo((object)1);
    }

    /// <summary>Binds a real file while retaining its statement token.</summary>
    /// <param name="root">Granted temporary directory.</param>
    /// <param name="token">Statement token.</param>
    /// <returns>Replayable file rows.</returns>
    private static ValueTask<SqlFileData> BindAsync(TransferRoot root, CancellationToken token)
    {
        var scan = new SqlFileScan(SqlFileAccess.Grant(root.Path)!, "read_csv", SqlFileOptions.Parse(CsvArguments), FileQueryOptions.Default);
        return scan.BindAsync(token);
    }

    /// <summary>Requires the input handle to have been released before its owner is removed.</summary>
    /// <param name="path">Input file.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertExclusiveAsync(string path)
    {
        await using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanWrite).IsTrue();
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks whole-file source ownership, lazy reading and cancellation.</summary>
public sealed class WholeFileLifetimeTests
{
    /// <summary>A one-byte content budget.</summary>
    private const int OneByte = 1;

    /// <summary>The single-file fixture name.</summary>
    private const string InputName = "input.txt";

    /// <summary>The first file in a multi-file scan.</summary>
    private const string FirstName = "a.txt";

    /// <summary>The content output column.</summary>
    private const string Content = "content";

    /// <summary>Re-enumerating the same query reopens the current file contents.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReenumerationSeesReplacement()
    {
        using var root = new TransferRoot();
        var path = root.Combine(InputName);
        await File.WriteAllTextAsync(path, "first", CancellationToken.None);
        var query = root.Database.QueryFilesSqlAsync("SELECT content FROM read_text('input.txt')", CancellationToken.None);
        var first = await query.SingleAsync();
        await File.WriteAllTextAsync(path, "replacement", CancellationToken.None);
        var second = await query.SingleAsync();
        await Assert.That(first[Content]).IsEqualTo("first");
        await Assert.That(second[Content]).IsEqualTo("replacement");
    }

    /// <summary>The source closes its file before yielding a row to the consumer.</summary>
    /// <param name="function">Whole-file reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_text")]
    [Arguments("read_blob")]
    public async Task HandleClosedBeforeYield(string function)
    {
        using var root = new TransferRoot();
        var path = root.Combine(InputName);
        await File.WriteAllTextAsync(path, "payload", CancellationToken.None);
        await using var cursor = root.Database.QueryFilesSqlAsync($"SELECT * FROM {function}('input.txt')", CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await Assert.That(exclusive.CanWrite).IsTrue();
        await Assert.That(cursor.Current["filename"]).IsEqualTo(InputName);
        if (function == "read_blob")
        {
            await Assert.That(cursor.Current[Content]).IsTypeOf<Blob>();
        }
    }

    /// <summary>Separate bind and consumer tokens remain active across repeated file occurrences.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeparateWholeFileTokens()
    {
        using var root = new TransferRoot();
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await File.WriteAllTextAsync(root.Combine(InputName), "data");
        var options = SqlFileOptions.Parse("['input.txt', 'input.txt']");
        var scan = new SqlFileScan(SqlFileAccess.Grant(root.Path)!, "read_text", options, FileQueryOptions.Default);
        var data = await scan.BindAsync(statement.Token);
        var all = await data.Rows.ToArrayAsync(consumer.Token);
        await Assert.That(all.Length).IsEqualTo(options.Paths.Length);
        await using var cursor = data.Rows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current[0]).IsEqualTo(InputName);
        await consumer.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Either cancellation token interrupts enumeration before the next file is read.</summary>
    /// <param name="consumerCancellation">Whether the enumerator token triggers cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationBetweenFiles(bool consumerCancellation)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(FirstName), "a", CancellationToken.None);
        await File.WriteAllTextAsync(root.Combine("b.txt"), "bb", CancellationToken.None);
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var query = root.Database.QueryFilesSqlAsync("SELECT content FROM read_text(['a.txt','b.txt'])", new(OneByte), statement.Token);
        await using var cursor = query.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await (consumerCancellation ? consumer : statement).CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>LIMIT ends the source before a later file exceeding the content budget is opened.</summary>
    /// <param name="function">Whole-file reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_text")]
    [Arguments("read_blob")]
    public async Task LimitAvoidsOversizedSecondFile(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(FirstName), "a", CancellationToken.None);
        await File.WriteAllTextAsync(root.Combine("b.txt"), "bb", CancellationToken.None);
        var sql = $"SELECT filename FROM {function}(['a.txt','b.txt']) LIMIT 1";
        var row = await root.Database.QueryFilesSqlAsync(sql, new(OneByte), CancellationToken.None).SingleAsync();
        await Assert.That(row["filename"]).IsEqualTo(FirstName);
    }
}

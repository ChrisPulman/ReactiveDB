// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Exercises directory publication and cleanup on every platform.</summary>
public sealed class SqlCopyPublicationTests
{
    /// <summary>Rows or entries expected after publication.</summary>
    private const int Two = 2;

    /// <summary>Append never opens an existing file for modification.</summary>
    /// <param name="codec">Transport codec.</param>
    /// <param name="suffix">File suffix.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("gzip", "gz")]
    [Arguments("zstd", "zst")]
    public async Task AppendsCompleteFiles(string codec, string suffix)
    {
        using var root = new TransferRoot();
        var sql = $"COPY (SELECT 1 AS id) TO 'out' (APPEND, COMPRESSION {codec})";
        _ = await root.ExecuteAsync(sql);
        var file = Directory.GetFiles(root.Combine("out"))[0];
        var bytes = await File.ReadAllBytesAsync(file);
        _ = await root.ExecuteAsync(sql);
        await Assert.That(await File.ReadAllBytesAsync(file)).IsEquivalentTo(bytes);
        var query = $"SELECT id FROM read_csv('out/**/*.csv.{suffix}', header=true)";
        var rows = await root.Database.QueryFilesSqlAsync(query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(async () => await root.ExecuteAsync($"COPY (SELECT 2 AS id) TO 'out/part-0.csv.{suffix}' (APPEND)")).Throws<IOException>();
        await Assert.That(await File.ReadAllBytesAsync(file)).IsEquivalentTo(bytes);
    }

    /// <summary>Only explicit overwrite replaces the previous directory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacesDatasetAndResolvesDeferredInput()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("COPY (SELECT 1 AS id, 'old' AS k) TO 'out' (PARTITION_BY (k))");
        Row[] rows = [new Dictionary<string, object?> { ["k"] = "new", ["id"] = 1 }, new Dictionary<string, object?> { ["k"] = "new", ["id"] = Two }];
        var deferred = new SqlDeferred(_ => ValueTask.FromResult(new SqlResult(["id", "k"], rows.ToAsyncEnumerable())), CancellationToken.None);
        var options = SqlTransferOptions.Parse("PARTITION_BY (K), OVERWRITE", "out", SqlTransferOptions.CopyTo);
        var count = await SqlTransferFiles.WriteDirectoryAsync(deferred.Result, SqlFileAccess.Grant(root.Path)!, root.Combine("out/"), options, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)Two);
        var file = Directory.GetFiles(root.Combine("out"), "*", SearchOption.AllDirectories)[0];
        await Assert.That(Path.GetFileName(Path.GetDirectoryName(file))).IsEqualTo("k=new");
        await Assert.That(Directory.GetFileSystemEntries(root.Path).Length).IsEqualTo(1);
    }

    /// <summary>Bad bindings leave no destination or staging directories.</summary>
    /// <param name="keys">Invalid projection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("missing")]
    [Arguments("id")]
    public async Task RejectsInvalidProjection(string keys)
    {
        using var root = new TransferRoot();
        await Assert.That(async () => await root.ExecuteAsync($"COPY (SELECT 1 AS id) TO 'out' (PARTITION_BY ({keys}))")).Throws<FormatException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>Empty input creates no data files and nested partition keys fail before publication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndInvalidPartitionKeys()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, k INTEGER[])");
        const string sql = "COPY src TO 'out' (PARTITION_BY (k), APPEND)";
        await Assert.That(await root.ExecuteAsync(sql)).IsEqualTo(0L);
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1, [1])");
        await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<NotSupportedException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Combine("out"))).IsEmpty();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([root.Combine("out")]);
    }

    /// <summary>Failure in a later partition discards earlier completed files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DiscardsCompletedPartitionsOnFailure()
    {
        using var root = new TransferRoot();
        var path = Directory.CreateDirectory(root.Combine("out")).FullName;
        var existing = Path.Combine(path, "old.csv");
        await File.WriteAllTextAsync(existing, "old");
        Row[] rows = [new Dictionary<string, object?> { ["k"] = "a", ["v"] = "ok" }, new Dictionary<string, object?> { ["k"] = "b", ["v"] = new[] { 1 } }];
        var source = new SqlResult(["k", "v"], rows.ToAsyncEnumerable());
        var options = SqlTransferOptions.Parse("PARTITION_BY (k), OVERWRITE", path, SqlTransferOptions.CopyTo);
        await Assert.That(async () => await SqlTransferFiles.WriteDirectoryAsync(source, SqlFileAccess.Grant(root.Path)!, path, options, CancellationToken.None))
            .Throws<NotSupportedException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([path]);
        await Assert.That(Directory.GetFileSystemEntries(path)).IsEquivalentTo([existing]);
        await Assert.That(await File.ReadAllTextAsync(existing)).IsEqualTo("old");
    }

    /// <summary>Cancellation during enumeration leaves no visible batch.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelsStagedAppend()
    {
        using var root = new TransferRoot();
        using var cancellation = new CancellationTokenSource();
        var path = Directory.CreateDirectory(root.Combine("out")).FullName;
        var source = new SqlResult(["k", "v"], CancelAsync(cancellation));
        var options = SqlTransferOptions.Parse("PARTITION_BY (k), APPEND", path, SqlTransferOptions.CopyTo);
        await Assert.That(async () => await SqlTransferFiles.WriteDirectoryAsync(source, SqlFileAccess.Grant(root.Path)!, path, options, cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([path]);
        await Assert.That(Directory.GetFileSystemEntries(path)).IsEmpty();
    }

    /// <summary>Read-only entries prevent publication even on hosts that permit unlinking them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesReadOnlyDatasetBeforeReplacement()
    {
        using var root = new TransferRoot();
        var path = Directory.CreateDirectory(root.Combine("out/k=old")).FullName;
        var file = Path.Combine(path, "original.csv");
        await File.WriteAllTextAsync(file, "original");
        var attributes = File.GetAttributes(file);
        File.SetAttributes(file, attributes | FileAttributes.ReadOnly);
        try
        {
            const string sql = "COPY (SELECT 1 AS id, 'new' AS k) TO 'out' (PARTITION_BY (k), OVERWRITE)";
            await Assert.That(async () => await root.ExecuteAsync(sql)).Throws<UnauthorizedAccessException>();
            await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([root.Combine("out")]);
            await Assert.That(Directory.GetFileSystemEntries(root.Combine("out"))).IsEquivalentTo([path]);
            await Assert.That(await File.ReadAllTextAsync(file)).IsEqualTo("original");
        }
        finally
        {
            File.SetAttributes(file, attributes);
        }
    }

    /// <summary>Loss of staging at the publication boundary restores the old directory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestoresAfterRenameFailure()
    {
        using var root = new TransferRoot();
        var path = Directory.CreateDirectory(root.Combine("out")).FullName;
        await Assert.That(() => SqlTransferFiles.PublishDirectory(root.Combine("missing"), path, true)).Throws<IOException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([path]);
    }

    /// <summary>Cancels after a row has entered staging.</summary>
    /// <param name="cancellation">Statement cancellation.</param>
    /// <returns>One partition row.</returns>
    private static async IAsyncEnumerable<Row> CancelAsync(CancellationTokenSource cancellation)
    {
        yield return new Dictionary<string, object?> { ["k"] = "a", ["v"] = "ok" };
        await cancellation.CancelAsync();
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Exercises directory publication and cleanup on every platform.</summary>
public sealed class SqlCopyPublicationTests
{
    /// <summary>Rows or entries expected after publication.</summary>
    private const int Two = 2;

    /// <summary>File in the original directory before replacement.</summary>
    private const string OldFileName = "old.csv";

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
        var existing = Path.Combine(path, OldFileName);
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
        await Assert.That(() => SqlTransferFiles.PublishDirectory(root.Combine("missing"), path, true, CancellationToken.None)).Throws<IOException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([path]);
    }

    /// <summary>Retries an overwrite and restores its backup following permanent denial or cancellation.</summary>
    /// <param name="outcome">The staging rename to simulate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("retry")]
    [Arguments("denial")]
    [Arguments("cancel")]
    [Arguments("blocked-restore")]
    public async Task DirectoryReplacementSurvivesRenameFailures(string outcome)
    {
        using var root = new TransferRoot();
        using var cancellation = new CancellationTokenSource();
        var target = Directory.CreateDirectory(root.Combine("out")).FullName;
        await File.WriteAllTextAsync(Path.Combine(target, OldFileName), "old");
        var options = SqlTransferOptions.Parse("OVERWRITE, PARTITION_BY (k)", target, SqlTransferOptions.CopyTo);
        Row[] partition = [new Dictionary<string, object?> { ["id"] = 1, ["k"] = "a" }];
        var source = new SqlResult(["id", "k"], partition.ToAsyncEnumerable());
        var rename = new DirectoryRename(outcome, cancellation);
        var run = () => SqlTransferFiles.WriteDirectoryAsync(source, SqlFileAccess.Grant(root.Path)!, target, options, cancellation.Token, rename.Move).AsTask();

        if (outcome == "retry")
        {
            await Assert.That(await run()).IsEqualTo(1L);
            await Assert.That(rename.Publishes).IsEqualTo(Two);
            await Assert.That(rename.Restores).IsEqualTo(0);
            await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([target]);
            await Assert.That(File.Exists(Path.Combine(target, "k=a", "part-0.csv"))).IsTrue();
        }
        else if (outcome == "blocked-restore")
        {
            var error = await Assert.That(run).Throws<UnauthorizedAccessException>();
            await Assert.That(error).IsSameReferenceAs(rename.Denied);
            await Assert.That(error!.Data["ReactiveDB.BackupRestorationFailure"]).IsSameReferenceAs(rename.RestoreDenied);
            var backup = (string)error.Data["ReactiveDB.BackupPath"]!;
            await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([backup]);
            await Assert.That(await File.ReadAllTextAsync(Path.Combine(backup, OldFileName))).IsEqualTo("old");
        }
        else
        {
            if (outcome == "cancel")
            {
                var error = await Assert.That(run).Throws<OperationCanceledException>();
                await Assert.That(error!.CancellationToken).IsEqualTo(cancellation.Token);
                await Assert.That(rename.Publishes).IsEqualTo(1);
            }
            else
            {
                var error = await Assert.That(run).Throws<UnauthorizedAccessException>();
                await Assert.That(error).IsSameReferenceAs(rename.Denied);
                await Assert.That(rename.Publishes).IsGreaterThan(Two);
            }

            await Assert.That(rename.Restores).IsEqualTo(Two);
            await Assert.That(await File.ReadAllTextAsync(Path.Combine(target, OldFileName))).IsEqualTo("old");
            await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([target]);
        }
    }

    /// <summary>Cancels after a row has entered staging.</summary>
    /// <param name="cancellation">Statement cancellation.</param>
    /// <returns>One partition row.</returns>
    private static async IAsyncEnumerable<Row> CancelAsync(CancellationTokenSource cancellation)
    {
        yield return new Dictionary<string, object?> { ["k"] = "a", ["v"] = "ok" };
        await cancellation.CancelAsync();
    }

    /// <summary>Injects operating system failures into actual directory moves.</summary>
    /// <param name="outcome">The failure to simulate.</param>
    /// <param name="cancellation">The caller's statement cancellation.</param>
    private sealed class DirectoryRename(string outcome, CancellationTokenSource cancellation)
    {
        /// <summary>Gets the first publication failure.</summary>
        internal UnauthorizedAccessException Denied { get; } = new("Staging rename denied.");

        /// <summary>Gets the permanent backup restoration failure.</summary>
        internal IOException RestoreDenied { get; } = new("Backup rename failed.");

        /// <summary>Gets the number of attempts to publish staging.</summary>
        internal int Publishes { get; private set; }

        /// <summary>Gets the number of attempts to restore the backup.</summary>
        internal int Restores { get; private set; }

        /// <summary>Executes the requested move under the Windows retry policy.</summary>
        /// <param name="from">Rename source.</param>
        /// <param name="to">Rename destination.</param>
        /// <param name="token">Cancellation before a rename attempt.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Move(string from, string to, CancellationToken token) =>
            FileReplacement.Move(from, to, false, true, Rename, token);

        /// <summary>Moves the directory or injects the selected failure.</summary>
        /// <param name="from">Rename source.</param>
        /// <param name="to">Rename destination.</param>
        /// <param name="overwrite">Ignored because directories require a vacant destination.</param>
        /// <exception cref="UnauthorizedAccessException">A temporary or persistent rename denial.</exception>
        /// <exception cref="IOException">A backup cannot be restored.</exception>
        private void Rename(string from, string to, bool overwrite)
        {
            _ = overwrite;
            if (from.EndsWith(".tmp", StringComparison.Ordinal))
            {
                using var stagedFile = File.Open(Path.Combine(from, "k=a", "part-0.csv"), FileMode.Open, FileAccess.Read, FileShare.None);
                Publishes++;
                if (outcome == "cancel")
                {
                    cancellation.Cancel();
                }

                if (outcome != "retry" || Publishes == 1)
                {
                    throw Publishes == 1 ? Denied : new UnauthorizedAccessException("Staging still denied.");
                }
            }

            if (from.EndsWith(".old", StringComparison.Ordinal))
            {
                Restores++;
                if (outcome == "blocked-restore")
                {
                    throw RestoreDenied;
                }

                if (Restores == 1)
                {
                    throw new UnauthorizedAccessException("Backup temporarily denied.");
                }
            }

            Directory.Move(from, to);
        }
    }
}

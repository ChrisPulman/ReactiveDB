// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks partition validation and metadata stream lifetime.</summary>
public sealed class FileMetadataEdgeTests
{
    /// <summary>Declared source column type.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Input file name.</summary>
    private const string FileName = "data.csv";

    /// <summary>Rejects empty and duplicate decoded partition keys.</summary>
    /// <param name="path">Root-relative input path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ordinary/=value/data.csv")]
    [Arguments("name=one/%4Eame=two/data.csv")]
    public async Task InvalidPartitionKeys_AreRejected(string path) =>
        await Assert.That(() => SqlFilePartitions.Read(path)).Throws<FormatException>();

    /// <summary>Empty partition discovery leaves the original relation unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyMetadata_ReturnsOriginalRelation()
    {
        var source = new TrackingRows();
        var data = new SqlFileData(["id"], [IntegerType], source.Read());
        var options = new SqlFileOptions([FileName], null, true, false, true, false, ',');
        var result = SqlFileMetadata.Append(data, "ordinary/data.csv", options, SqlFilePartitions.Read("ordinary/data.csv"), CancellationToken.None);
        await Assert.That(result).IsSameReferenceAs(data);
    }

    /// <summary>Disposing a metadata cursor early also disposes its input cursor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposal_ClosesSource()
    {
        var source = new TrackingRows();
        var data = new SqlFileData(["id"], [IntegerType], source.Read());
        var options = new SqlFileOptions([FileName], "path", false, false, true, false, ',');
        var result = SqlFileMetadata.Append(data, "dir/data.csv", options, null, CancellationToken.None);
        await using (var cursor = result.Rows.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[0]).IsEqualTo(1);
            await Assert.That(cursor.Current[1]).IsEqualTo("dir/data.csv");
        }

        await Assert.That(source.Disposed).IsTrue();
    }

    /// <summary>Consumer cancellation is checked even when an input does not observe its token.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConsumerCancellation_DisposesSource()
    {
        var source = new TrackingRows();
        var data = new SqlFileData(["id"], [IntegerType], source.Read());
        var options = new SqlFileOptions([FileName], "path", false, false, true, false, ',');
        var result = SqlFileMetadata.Append(data, FileName, options, null, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await using (var cursor = result.Rows.GetAsyncEnumerator(cancellation.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(source.Disposed).IsTrue();
    }

    /// <summary>Checks that both a pending read and asynchronous cleanup are awaited.</summary>
    /// <param name="finish">Whether to read to completion or close after the first row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PendingSource_AwaitsDisposal(bool finish)
    {
        var releaseRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseClose = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var data = new SqlFileData(["id"], [IntegerType], Read());
        var options = new SqlFileOptions([FileName], "path", false, false, true, false, ',');
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var result = SqlFileMetadata.Append(data, FileName, options, null, statement.Token);
        var cursor = result.Rows.GetAsyncEnumerator(consumer.Token);
        var pending = cursor.MoveNextAsync();
        var blocked = !pending.IsCompleted;
        releaseRead.SetResult();
        var found = await pending;
        var path = cursor.Current[1];
        var closing = CloseAsync();
        var waiting = !closing.IsCompleted;
        releaseClose.SetResult();
        await closing;
        await Assert.That(blocked).IsTrue();
        await Assert.That(found).IsTrue();
        await Assert.That(path).IsEqualTo(FileName);
        await Assert.That(waiting).IsTrue();

        async Task CloseAsync()
        {
            if (finish)
            {
                await Assert.That(await cursor.MoveNextAsync()).IsFalse();
            }

            await cursor.DisposeAsync();
        }

        async IAsyncEnumerable<object?[]> Read()
        {
            try
            {
                await releaseRead.Task;
                yield return [1];
            }
            finally
            {
                await releaseClose.Task;
            }
        }
    }

    /// <summary>Tracks disposal of a source that ignores consumer cancellation.</summary>
    private sealed class TrackingRows
    {
        /// <summary>Gets whether the input was disposed.</summary>
        public bool Disposed { get; private set; }

        /// <summary>Yields two independently allocated rows.</summary>
        /// <returns>Source rows.</returns>
        public async IAsyncEnumerable<object?[]> Read()
        {
            const int secondValue = 2;
            try
            {
                await Task.CompletedTask;
                yield return [1];
                yield return [secondValue];
            }
            finally
            {
                Disposed = true;
            }
        }
    }
}

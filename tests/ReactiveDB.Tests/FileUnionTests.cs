// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit CSV file-list schema composition.</summary>
public sealed class FileUnionTests
{
    /// <summary>Widened integer column type.</summary>
    private const string BigIntegerType = "BIGINT";

    /// <summary>Integer declaration.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>First input filename.</summary>
    private const string FirstFile = "a.csv";

    /// <summary>Second input filename.</summary>
    private const string SecondFile = "b.csv";

    /// <summary>Promoted sample value.</summary>
    private const long PromotedValue = 7;

    /// <summary>Number of source records.</summary>
    private const int RowCount = 2;

    /// <summary>Name column.</summary>
    private const string NameColumn = "name";

    /// <summary>First-only column.</summary>
    private const string LeftColumn = "left_value";

    /// <summary>Second-only column.</summary>
    private const string RightColumn = "right_value";

    /// <summary>Union by name reorders later columns and preserves source order.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ChangedColumnOrderMapsByName()
    {
        var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, FirstFile), "id,name\n1,alpha\n");
            await File.WriteAllTextAsync(Path.Combine(root, SecondFile), "name,id\nbeta,2\n");
            var database = new Database { FileTransferRoot = root };
            var rows = await database.QueryFilesSqlAsync("SELECT * FROM read_csv(['a.csv','b.csv'], union_by_name=true)", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(RowCount);
            await Assert.That(rows[0][NameColumn]).IsEqualTo("alpha");
            await Assert.That(rows[1][NameColumn]).IsEqualTo("beta");
            await Assert.That(string.Join(",", rows[1].Keys)).IsEqualTo("id,name");
            await Assert.That(async () => await database.QueryFilesSqlAsync(
                "SELECT * FROM read_csv(['a.csv','b.csv'])",
                CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Missing columns receive nulls and new columns follow first-seen order.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MissingColumnsArePadded()
    {
        var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, FirstFile), "id,left_value\n1,left\n");
            await File.WriteAllTextAsync(Path.Combine(root, SecondFile), "id,right_value\n2,right\n");
            var database = new Database { FileTransferRoot = root };
            var rows = await database.QueryFilesSqlAsync("SELECT * FROM read_csv(['a.csv','b.csv'], union_by_name=true)", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(RowCount);
            await Assert.That(string.Join(",", rows[0].Keys)).IsEqualTo("id,left_value,right_value");
            await Assert.That(rows[0][LeftColumn]).IsEqualTo("left");
            await Assert.That(rows[0][RightColumn]).IsNull();
            await Assert.That(rows[1][LeftColumn]).IsNull();
            await Assert.That(rows[1][RightColumn]).IsEqualTo("right");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Conversion errors in a later file remain visible rather than becoming padding nulls.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LaterFileConversionErrorIsNotSwallowed()
    {
        var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, FirstFile), "id\n1\n");
            await File.WriteAllTextAsync(Path.Combine(root, SecondFile), "id\ninvalid\n");
            var database = new Database { FileTransferRoot = root };
            await Assert.That(async () => await database.QueryFilesSqlAsync(
                "SELECT * FROM read_csv(['a.csv','b.csv'], header=true, columns={'id':'INTEGER'}, union_by_name=true)",
                CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Early termination must await the active source even when converting its output.</summary>
    /// <param name="promote">Whether to widen the first source's integers.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AwaitSourceDisposal(bool promote)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new SqlFileData(["id"], [IntegerType], GatedRows(release.Task));
        var second = new SqlFileData(["id"], [promote ? BigIntegerType : IntegerType], Rows());
        using var operation = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var combined = SqlFileUnion.Combine([first, second], false, operation.Token);
        var cursor = combined.Rows.GetAsyncEnumerator(enumeration.Token);
        var found = await cursor.MoveNextAsync();
        var pending = cursor.DisposeAsync();
        var waited = !pending.IsCompleted;
        release.SetResult();
        await pending;
        await Assert.That(found).IsTrue();
        await Assert.That(waited).IsTrue();
    }

    /// <summary>Internal union promotes numeric values while retaining nulls.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InternalNumericPromotionPreservesNull()
    {
        var first = new SqlFileData(["id"], [IntegerType], Rows([(int)PromotedValue], [null]));
        var second = new SqlFileData(["ID"], [BigIntegerType], Rows([PromotedValue]));
        var combined = SqlFileUnion.Combine([first, second], false, CancellationToken.None);
        await Assert.That(combined.Types[0]).IsEqualTo(BigIntegerType);
        var rows = await combined.Rows.ToArrayAsync();
        await Assert.That(rows[0][0]).IsEqualTo(PromotedValue);
        await Assert.That(rows[1][0]).IsNull();
        await Assert.That(rows[2][0]).IsEqualTo(PromotedValue);
    }

    /// <summary>Invalid internal schema shapes fail before row enumeration.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InternalMalformedSchemasFail()
    {
        await Assert.That(static () => SqlFileUnion.Combine(null!, false, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlFileUnion.Combine([], false, CancellationToken.None)).Throws<FormatException>();
        var mismatch = new SqlFileData(["id"], [], Rows());
        var duplicate = new SqlFileData(["id", "ID"], [IntegerType, IntegerType], Rows());
        var unnamed = new SqlFileData([string.Empty], [IntegerType], Rows());
        foreach (var input in new[] { mismatch, duplicate, unnamed })
        {
            await Assert.That(() => SqlFileUnion.Combine([input], true, CancellationToken.None)).Throws<FormatException>();
        }

        object?[] emptyRow = [];
        var malformed = new SqlFileData(["id"], [IntegerType], Rows(emptyRow));
        var combined = SqlFileUnion.Combine([malformed], false, CancellationToken.None);
        await Assert.That(async () => await combined.Rows.ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Identity paths reuse rows and cancellation interrupts a partially consumed union.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InternalIdentityAndCancellation()
    {
        object?[] original = [(int)PromotedValue];
        var input = new SqlFileData(["id"], [IntegerType], Rows(original, original));
        using var cancellation = new CancellationTokenSource();
        var combined = SqlFileUnion.Combine([input], false, cancellation.Token);
        await using var cursor = combined.Rows.GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(ReferenceEquals(cursor.Current, original)).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(() => SqlFileUnion.Combine([input], false, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Strict width and incompatible type declarations fail while unknown types stay conservative.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InternalSchemaCompatibilityBranches()
    {
        var first = new SqlFileData(["id"], [IntegerType], Rows());
        var wide = new SqlFileData(["id", "name"], [IntegerType, "VARCHAR"], Rows());
        await Assert.That(() => SqlFileUnion.Combine([first, wide], false, CancellationToken.None)).Throws<FormatException>();
        var incompatible = new SqlFileData(["id"], ["STRUCT(value INTEGER)"], Rows());
        await Assert.That(() => SqlFileUnion.Combine([first, incompatible], true, CancellationToken.None)).Throws<FormatException>();
        object?[] nullRow = [null];
        var unknown = new SqlFileData(["id"], [null], Rows(nullRow));
        var combined = SqlFileUnion.Combine([unknown, first], true, CancellationToken.None);
        var rows = await combined.Rows.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][0]).IsNull();
        var empty = new SqlFileData([], [], Rows());
        var emptyUnion = SqlFileUnion.Combine([empty], false, CancellationToken.None);
        await Assert.That(emptyUnion.Names.Length).IsEqualTo(0);
        await Assert.That((await emptyUnion.Rows.ToArrayAsync()).Length).IsEqualTo(0);
    }

    /// <summary>Successful exhaustion releases the combined query and consumer cancellation registrations.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CompletedUnionReleasesLinkedCancellation()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var observed = CancellationToken.None;
        var input = new SqlFileData(["id"], [IntegerType], CaptureAsync());
        var combined = SqlFileUnion.Combine([input], false, query.Token);
        await using var cursor = combined.Rows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current[0]).IsEqualTo(1);
        await Assert.That(observed.CanBeCanceled).IsTrue();
        await Assert.That(observed == query.Token || observed == consumer.Token).IsFalse();
        await Assert.That(await cursor.MoveNextAsync()).IsFalse();
        await query.CancelAsync();
        await consumer.CancelAsync();
        await Assert.That(observed.IsCancellationRequested).IsFalse();

        async IAsyncEnumerable<object?[]> CaptureAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
        {
            observed = token;
            await Task.CompletedTask;
            yield return [1];
        }
    }

    /// <summary>Supplies explicitly typed internal rows.</summary>
    /// <param name="rows">Rows to enumerate.</param>
    /// <returns>The row stream.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(params object?[][] rows)
    {
        await Task.CompletedTask;
        foreach (var row in rows)
        {
            yield return row;
        }
    }

    /// <summary>Holds asynchronous cleanup until the test releases the source.</summary>
    /// <param name="release">Signal allowing cleanup to finish.</param>
    /// <returns>One integer row.</returns>
    private static async IAsyncEnumerable<object?[]> GatedRows(Task release)
    {
        try
        {
            yield return [(int)PromotedValue];
        }
        finally
        {
            await release;
        }
    }
}
